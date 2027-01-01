using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AttachBox;
public sealed class Bridge
{
 public string? HostVersion {get;init;}
 public string Root {get;}=Environment.GetEnvironmentVariable("ATTACHBOX_DATA_DIR")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AttachBox","templates");
 public string Cache {get;}=Environment.GetEnvironmentVariable("ATTACHBOX_CLIPBOARD_DIR")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AttachBox","clipboard");
 HistoryStore? history;public HistoryStore History=>history??=new HistoryStore(Cache);
 public static string Str(JsonObject m,string key,string fallback="")=>m[key]?.GetValueKind()==JsonValueKind.String?m[key]!.GetValue<string>():fallback;
 static long Number(JsonObject m,string key,long fallback=0)=>m[key] is JsonValue v&&v.TryGetValue<long>(out var n)?n:fallback;
 static bool Flag(JsonObject m,string key)=>m[key] is JsonValue v&&v.TryGetValue<bool>(out var b)&&b;
 static Exception Error(string message)=>new InvalidOperationException(message);
 public Dictionary<string,object?>? Item(string path)
 {
  if(!Path.IsPathFullyQualified(path))return null;
  var info=new FileInfo(path);if(!info.Exists||(info.Attributes&FileAttributes.Directory)!=0)return null;
  return new(){["path"]=Path.GetFullPath(path),["name"]=info.Name,["size"]=info.Length,["stamp"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()};
 }
 public void CleanCache()
 {
  Directory.CreateDirectory(Cache);
  var expiry=DateTime.UtcNow.AddMilliseconds(-History.Read().retentionMs);
  var files=new DirectoryInfo(Cache).EnumerateFiles().Where(info=>info.Name.StartsWith("Текст-",StringComparison.Ordinal)||info.Name.StartsWith("Снимок-",StringComparison.Ordinal)).OrderByDescending(info=>info.LastWriteTimeUtc).ToArray();
  for(int i=0;i<files.Length;i++)try{if(i>=300||files[i].LastWriteTimeUtc<expiry)files[i].Delete();}catch(IOException){}catch(UnauthorizedAccessException){}
 }
 public Dictionary<string,object?> TextSnapshot(string text)
 {
  if(string.IsNullOrWhiteSpace(text))throw Error("Пустой текст.");
  if(text.Length>1048576||Encoding.UTF8.GetByteCount(text)>1048576)throw Error("Текст больше 1 МБ. Скопируйте меньший фрагмент.");
  var bytes=Encoding.UTF8.GetBytes(text);
  Directory.CreateDirectory(Cache);var path=Path.Combine(Cache,"Текст-"+Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()+".txt");
  var temporary=path+"."+Guid.NewGuid()+".tmp";try{File.WriteAllBytes(temporary,bytes);File.Move(temporary,path,true);}finally{if(File.Exists(temporary))File.Delete(temporary);}
  var row=Item(path)!;row["kind"]="text";row["contentKind"]="text";row["mime"]="text/plain";row["preview"]=Prefix(text,600);row["name"]=Prefix(Regex.Replace(text.Trim(),@"\s+"," "),60);return row;
 }
 static string Prefix(string text,int count)=>string.Concat(text.EnumerateRunes().Take(count).Select(r=>r.ToString()));
 public object Chunk(string path,long offset)
 {
  using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
  if(offset<0||offset>file.Length)throw Error("Неверная позиция файла.");file.Position=offset;
  var data=new byte[(int)Math.Min(384*1024,file.Length-offset)];file.ReadExactly(data);
  return new {data=Convert.ToBase64String(data),end=offset+data.Length>=file.Length,size=file.Length};
 }
 public object Handle(JsonObject m,Func<string,object>? thumbnail=null)
 {
  var op=Str(m,"op");if(op.StartsWith("template-",StringComparison.Ordinal))return Template(m);
  if(op=="ping")return new {platform="Windows",ready=true,clipboardText=true,version=HostVersion,history=History.Read()};
  if(op=="history-get")return History.Read();
  if(op=="history-update"){var policy=History.Update(m);CleanCache();return policy;}
  if(op=="test-clean-cache"&&Environment.GetEnvironmentVariable("ATTACHBOX_TEST_MODE")=="1"){CleanCache();return new {ok=true};}
  if(op=="test-text-snapshot"&&Environment.GetEnvironmentVariable("ATTACHBOX_TEST_MODE")=="1")return TextSnapshot(Str(m,"text"));
  var path=Str(m,"path");if(Item(path)==null)throw Error("Файл перемещён, удалён или недоступен.");
  if(op=="chunk")return Chunk(path,Number(m,"offset"));if(op=="thumb"&&thumbnail!=null)return thumbnail(path);
  throw Error(op=="thumb"?"Нет миниатюры":"Неизвестная команда.");
 }
 SqliteConnection Open()
 {
  Directory.CreateDirectory(Root);var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(Root,"templates.sqlite3"),DefaultTimeout=5,Pooling=false}.ToString());try{db.Open();
  Run(db,"PRAGMA foreign_keys=ON");Run(db,"PRAGMA journal_mode=WAL");
  Run(db,"CREATE TABLE IF NOT EXISTS templates(id TEXT PRIMARY KEY,name TEXT NOT NULL,shortcut TEXT NOT NULL DEFAULT '',shortcut_key TEXT NOT NULL DEFAULT '',updated REAL NOT NULL,deleted INTEGER NOT NULL DEFAULT 0)");
  Run(db,"CREATE UNIQUE INDEX IF NOT EXISTS unique_shortcut ON templates(shortcut_key) WHERE deleted=0 AND shortcut_key<>''");
  Run(db,"CREATE TABLE IF NOT EXISTS files(template_id TEXT NOT NULL REFERENCES templates(id),position INTEGER NOT NULL,name TEXT NOT NULL,mime TEXT NOT NULL,path TEXT NOT NULL,size INTEGER NOT NULL,content_kind TEXT NOT NULL DEFAULT 'file',PRIMARY KEY(template_id,position))");
  if(!Rows(db,"PRAGMA table_info(files)").Any(row=>Convert.ToString(row["name"])=="content_kind"))Run(db,"ALTER TABLE files ADD COLUMN content_kind TEXT NOT NULL DEFAULT 'file'");return db;}catch{db.Dispose();throw;}
 }
 static SqliteCommand Command(SqliteConnection db,string sql,object?[] args)
 {
  var cmd=db.CreateCommand();for(int i=0;i<args.Length;i++){sql=ReplaceFirst(sql,"?","$p"+i);cmd.Parameters.AddWithValue("$p"+i,args[i]??DBNull.Value);}cmd.CommandText=sql;return cmd;
 }
 static string ReplaceFirst(string s,string old,string value){int i=s.IndexOf(old,StringComparison.Ordinal);return i<0?s:s[..i]+value+s[(i+old.Length)..];}
 static void Run(SqliteConnection db,string sql,params object?[] args){using var cmd=Command(db,sql,args);cmd.ExecuteNonQuery();}
 static List<Dictionary<string,object?>> Rows(SqliteConnection db,string sql,params object?[] args)
 {
  using var cmd=Command(db,sql,args);using var reader=cmd.ExecuteReader();var rows=new List<Dictionary<string,object?>>();
  while(reader.Read()){var row=new Dictionary<string,object?>();for(int i=0;i<reader.FieldCount;i++)row[reader.GetName(i)]=reader.IsDBNull(i)?null:reader.GetValue(i);rows.Add(row);}return rows;
 }
 static object Info(SqliteConnection db,Dictionary<string,object?> row)
 {
  var id=(string)row["id"]!;var files=Rows(db,"SELECT * FROM files WHERE template_id=? ORDER BY position",id).Select(f=>new {name=f["name"],mime=f["mime"],size=f["size"],kind="template",contentKind=f["content_kind"],templateId=id,index=f["position"],path=f["path"],snapshot=Path.GetFileName((string)f["path"]!),key=$"t:{id}:{f["position"]}"}).ToArray();
  var shortcut=(string)row["shortcut"]!;return new {id,name=row["name"],shortcut=shortcut.Length==0?null:JsonNode.Parse(shortcut),updatedAt=row["updated"],files};
 }
 static object List(SqliteConnection db)=>new {templates=Rows(db,"SELECT * FROM templates WHERE deleted=0 ORDER BY updated DESC").Select(row=>Info(db,row)).ToArray()};
 static (string,string) Shortcut(JsonNode? raw)
 {
  if(raw is not JsonObject s)return ("","");var code=Str(s,"code");bool ctrl=Flag(s,"ctrl"),alt=Flag(s,"alt"),shift=Flag(s,"shift"),meta=Flag(s,"meta");
  if(!Regex.IsMatch(code,@"^(Key[A-Z]|Digit[0-9]|F([1-9]|1[0-2]))$")||!(ctrl||alt||meta))throw Error("Используйте Ctrl или Alt с буквой, цифрой либо F-клавишей.");
  if(meta||alt&&code=="F4"||alt&&!ctrl&&!shift&&code=="KeyV"||ctrl&&!alt&&!shift&&new[]{"KeyW","KeyQ","KeyR","KeyL","KeyT","KeyN","KeyC","KeyV","KeyX","KeyA","KeyZ","KeyS","KeyF","KeyP"}.Contains(code))throw Error("Сочетание занято браузером или системой. Например, используйте Alt+Shift+1.");
  var normalized=new {code,ctrl,alt,shift,meta,label=Prefix(Str(s,"label",code),40)};return (JsonSerializer.Serialize(normalized),$"{ctrl.ToString().ToLowerInvariant()}:{alt.ToString().ToLowerInvariant()}:{shift.ToString().ToLowerInvariant()}:{meta.ToString().ToLowerInvariant()}:{code}");
 }
 object Template(JsonObject m)
 {
  using var db=Open();var op=Str(m,"op");var id=Str(m,"idTemplate");
  if(op=="template-list")return List(db);
  if(op=="template-chunk"){
   long index=Number(m,"index",-1);var found=Rows(db,"SELECT files.* FROM files JOIN templates ON templates.id=files.template_id WHERE template_id=? AND position=? AND deleted=0",id,index).FirstOrDefault();
   if(found==null)throw Error("Файл шаблона не найден.");if(Str(m,"snapshot") is string snapshot&&snapshot.Length>0&&snapshot!=Path.GetFileName((string)found["path"]!))throw Error("Шаблон изменился. Вызовите его заново.");return Chunk((string)found["path"]!,Number(m,"offset"));
  }
  if(op=="template-delete"||op=="template-restore"){
   var found=Rows(db,"SELECT * FROM templates WHERE id=?",id).FirstOrDefault()??throw Error("Шаблон не найден.");
   if(op=="template-restore"&&Convert.ToString(found["shortcut_key"])!=""&&Rows(db,"SELECT id FROM templates WHERE deleted=0 AND shortcut_key=? AND id<>?",found["shortcut_key"],id).Count!=0)Run(db,"UPDATE templates SET shortcut='',shortcut_key='' WHERE id=?",id);
   Run(db,"UPDATE templates SET deleted=? WHERE id=?",op=="template-delete"?1:0,id);return List(db);
  }
  if(op!="template-save")throw Error("Неизвестная команда шаблона.");
  var name=Str(m,"name").Trim();if(name.Length==0||name.EnumerateRunes().Count()>80)throw Error("Введите название шаблона — до 80 символов.");
  if(m["files"] is not JsonArray sources||sources.Count<1||sources.Count>100)throw Error("Добавьте от 1 до 100 файлов.");
  var (shortcut,key)=Shortcut(m["shortcut"]);var templateId=id.Length==0?Guid.NewGuid().ToString():id;
  if(!Guid.TryParse(templateId,out _))throw Error("Некорректный идентификатор шаблона.");
  if(id.Length!=0&&Rows(db,"SELECT id FROM templates WHERE id=? AND deleted=0",id).Count==0)throw Error("Шаблон уже удалён.");
  if(key.Length!=0&&Rows(db,"SELECT id FROM templates WHERE deleted=0 AND shortcut_key=? AND id<>?",key,templateId).Count!=0)throw Error("Это сочетание уже назначено другому шаблону.");
  var directory=Path.Combine(Root,Guid.NewGuid().ToString());Directory.CreateDirectory(directory);bool committed=false;long totalSize=0;
  try{
   var staged=new List<(string name,string mime,string path,long size,string kind)>();
   foreach(var node in sources){
    if(node is not JsonObject source)throw Error("Некорректный файл.");string path,fileName,mime,kind;
    if(Str(source,"kind")=="template"){
     var old=Rows(db,"SELECT files.* FROM files JOIN templates ON templates.id=files.template_id WHERE template_id=? AND position=? AND deleted=0",Str(source,"templateId"),Number(source,"index",-1)).FirstOrDefault()??throw Error("Сохранённый файл недоступен.");
     path=(string)old["path"]!;if(Str(source,"snapshot") is string snapshot&&snapshot.Length>0&&snapshot!=Path.GetFileName(path))throw Error("Шаблон изменился. Откройте его заново.");fileName=(string)old["name"]!;mime=(string)old["mime"]!;kind=(string)old["content_kind"]!;
    }else{
     path=Str(source,"path");kind=Str(source,"contentKind")=="text"||Str(source,"kind")=="text"?"text":"file";fileName=kind=="text"?Prefix(Str(source,"name","Текст"),120):Path.GetFileName(path);mime=Str(source,"mime");
    }
    if(Item(path)==null)throw Error("Файл перемещён, удалён или недоступен.");
    var sourceSize=new FileInfo(path).Length;totalSize+=sourceSize;if(totalSize>256L*1024*1024)throw Error("Общий размер шаблона превышает 256 МБ.");
    var dir=Directory.CreateDirectory(Path.Combine(directory,staged.Count.ToString()));var dest=Path.Combine(dir.FullName,kind=="text"?"Текст.txt":Path.GetFileName(fileName));File.Copy(path,dest);var actualSize=new FileInfo(dest).Length;if(actualSize!=sourceSize)throw Error("Файл изменился во время сохранения. Повторите выбор.");if(totalSize>256L*1024*1024||actualSize>256L*1024*1024)throw Error("Общий размер шаблона превышает 256 МБ.");staged.Add((fileName,mime,dest,actualSize,kind));
   }
   var previous=Rows(db,"SELECT path FROM files WHERE template_id=?",templateId);
   Run(db,"BEGIN IMMEDIATE");try{
    Run(db,"INSERT INTO templates(id,name,shortcut,shortcut_key,updated,deleted) VALUES(?,?,?,?,?,0) ON CONFLICT(id) DO UPDATE SET name=excluded.name,shortcut=excluded.shortcut,shortcut_key=excluded.shortcut_key,updated=excluded.updated,deleted=0",templateId,name,shortcut,key,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    Run(db,"DELETE FROM files WHERE template_id=?",templateId);
    for(int i=0;i<staged.Count;i++){var f=staged[i];Run(db,"INSERT INTO files(template_id,position,name,mime,path,size,content_kind) VALUES(?,?,?,?,?,?,?)",templateId,i,f.name,f.mime,f.path,f.size,f.kind);}
    Run(db,"COMMIT");committed=true;
   }catch{Run(db,"ROLLBACK");throw;}
   foreach(var old in previous)try{var path=(string)old["path"]!;if(Path.GetFullPath(path).StartsWith(Path.GetFullPath(Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
   return new {template=Info(db,Rows(db,"SELECT * FROM templates WHERE id=?",templateId)[0])};
  }finally{if(!committed)try{Directory.Delete(directory,true);}catch(IOException){}catch(UnauthorizedAccessException){}}
 }
}
