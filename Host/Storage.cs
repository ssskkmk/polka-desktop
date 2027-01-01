using AttachBox;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Runtime.InteropServices;
using static AttachBox.Bridge;

internal sealed partial class Shelf {
 static readonly string StateFile=Path.Combine(Program.Data,"state.json");
 JsonObject state=new();
 JsonArray Clips=>(JsonArray)(state["clips"]??=new JsonArray());
 JsonArray Hidden=>(JsonArray)(state["hidden"]??=new JsonArray());
 JsonObject Settings=>(JsonObject)(state["settings"]??=new JsonObject());
 long Now=>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
 string? captureError;
 public int HistoryGeneration { get; private set; }
 static JsonObject ReadState(string file){
  var data=JsonNode.Parse(File.ReadAllText(file)) as JsonObject??throw new JsonException();
  if(data["clips"] is JsonNode clips)foreach(var entry in clips.AsArray()){
   if(entry is not JsonObject row||string.IsNullOrEmpty(Str(row,"path"))||string.IsNullOrEmpty(Str(row,"name"))||
      row["stamp"] is not JsonValue stamp||!stamp.TryGetValue<long>(out _))throw new JsonException();
  }
  if(data["settings"] is JsonNode cfg){
   var settings=cfg.AsObject();
   if(settings["scale"] is JsonNode scale&&scale.GetValue<double>() is <0.7 or >1.3)throw new JsonException();
  }
  if(data["hidden"] is JsonNode hidden)foreach(var item in hidden.AsArray())if(item?.GetValue<string>()==null)throw new JsonException();
  _=data["cutoff"]?.GetValue<long>();_=data["winter"]?.GetValue<bool>();
  return data;
 }
 void Save(){
  File.WriteAllText(StateFile+".new",state.ToJsonString());
  File.Move(StateFile+".new",StateFile,true);
 }
 void Prune(){
  long since=Now-bridge.History.Read().retentionMs;
  for(int i=Clips.Count-1;i>=0;i--)
   if(i>=300||Clips[i]!["stamp"]!.GetValue<long>()<=since)Clips.RemoveAt(i);
 }
 public void Send(object value){
  var m=JsonSerializer.SerializeToNode(value)!.AsObject();
  captureError=m["clipboardError"]?.GetValue<string>();
  if(m["clips"] is JsonArray rows){
   var seen=new HashSet<string>(StringComparer.Ordinal);
   var merged=new JsonArray();
   foreach(var row in rows.Concat(Clips)){
    var path=row!["path"]!.GetValue<string>();
    if(!seen.Add(path))continue;
    var copy=row.DeepClone();copy["key"]="c:"+path;merged.Add(copy);
    if(merged.Count==300)break;
   }
   state["clips"]=merged;
   Prune();Save();
  }
  if(Visible)Post(new {refresh=true});
 }
 [DllImport("shell32.dll")]static extern int SHGetKnownFolderPath(in Guid id,uint flags,IntPtr token,[MarshalAs(UnmanagedType.LPWStr)]out string path);
 readonly SemaphoreSlim thumbnails=new(2);
 List<object> Downloads(long since,HashSet<string> hiddenKeys){
  var list=new List<object>();
  string folder=Path.Combine(Program.Data,"Downloads");
  if(!test&&SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"),0,0,out folder)!=0)throw new IOException("Windows не нашла папку загрузок.");
  if(test&&!Directory.Exists(folder))return list;
  var hidden=hiddenKeys;
  foreach(var f in new DirectoryInfo(folder).EnumerateFiles().Where(f=>(f.Attributes&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))==0).OrderByDescending(f=>f.CreationTimeUtc)){
   var stamp=new DateTimeOffset(f.CreationTimeUtc).ToUnixTimeMilliseconds();
   if(stamp<=since||list.Count>=300)break;
   var key="d:"+stamp+":"+f.FullName;
   if(hidden.Contains(key)||new[]{".part",".crdownload",".tmp",".download"}.Contains(f.Extension.ToLowerInvariant()))continue;
   list.Add(new{key,path=f.FullName,name=f.Name,size=f.Length,modified=f.LastWriteTimeUtc.Ticks.ToString(),stamp});
  }
  return list;
 }
 JsonArray Templates()=>JsonSerializer.SerializeToNode(bridge.Handle(new JsonObject{["op"]="template-list"}))!["templates"]!.AsArray();
 async Task<object?> Dispatch(JsonObject m){
  string op=Str(m,"op");
  switch(op){
   case "list":
    Prune();
    var privacy=bridge.History.Read();
    var since=Math.Max(Now-privacy.retentionMs,state["cutoff"]?.GetValue<long>()??0);
    var hidden=Hidden.Select(x=>x!.GetValue<string>()).ToHashSet();
    List<object> downloads;
    string? warning=captureError;
    try{downloads=await Task.Run(()=>Downloads(since,hidden));}
    catch(Exception e)when(e is IOException or UnauthorizedAccessException){
     downloads=new();warning??="Не удалось открыть загрузки. Проверьте доступ к папке.";
    }
    return new{clips=Clips,downloads,ready=true,privacy,clipboardError=warning};
   case "startup-get":return StartupEnabled();
   case "startup-set":return SetStartup(m["enabled"]!.GetValue<bool>());
   case "winter-get":return state["winter"]?.GetValue<bool>()??true;
   case "winter-set":
    bool previous=state["winter"]?.GetValue<bool>()??true;
    state["winter"]=m["enabled"]!.GetValue<bool>();
    try{Save();}catch{state["winter"]=previous;throw;}
    SyncSnow();return state["winter"];
   case "settings-get":return Settings;
   case "settings-save":
    var next=m["settings"]!.AsObject();
    if(m["patch"]?["shortcut"]!=null)RegisterOpening(next["shortcut"]!.AsObject());
    state["settings"]=next.DeepClone();Save();return Settings;
   case "shelf-layout-save":state["layout"]=m["layout"]!.DeepClone();Save();return state["layout"];
   case "shelf-layout-get":return state["layout"]??new JsonObject{["ratio"]=0.5};
   case "layout":return ResizePanel(m);
   case "privacy-get":return bridge.History.Read();
   case "privacy-save":
    var policy=bridge.History.Update(m["patch"]!.AsObject());Prune();Save();bridge.CleanCache();return policy;
   case "clear":
    HistoryGeneration++;Clips.Clear();Hidden.Clear();state["cutoff"]=Now;captureError=null;Save();
    foreach(var pattern in new[]{"Текст-*.txt","Снимок-*.png"})
     foreach(var file in Directory.EnumerateFiles(bridge.Cache,pattern))File.Delete(file);
    return true;
   case "remove":
    var key=Str(m,"key");
    if(key.StartsWith("d:")){Hidden.Add(key);if(Hidden.Count>600)Hidden.RemoveAt(0);}
    else for(int i=Clips.Count-1;i>=0;i--)if(Clips[i]!["key"]!.GetValue<string>()==key)Clips.RemoveAt(i);
    Save();return true;
   case "thumb":
    await thumbnails.WaitAsync();
    try{return await Task.Run(()=>bridge.Handle(m,thumbnail));}
    finally{thumbnails.Release();}
   case "template-list":return await Task.Run(Templates);
   case "template-save":case "template-delete":case "template-restore":
    m["idTemplate"]=Str(m,"id");
    var response=JsonSerializer.SerializeToNode(await Task.Run(()=>bridge.Handle(m)))!;
    RegisterTemplates();return response["template"]??response["templates"];
   case "close":await Dismiss();return true;
   case "pick":
    using(var dialog=new OpenFileDialog{Multiselect=true}){
     return dialog.ShowDialog(this)==DialogResult.OK?dialog.FileNames.Select(bridge.Item).ToArray():Array.Empty<object?>();
    }
   case "paste":case "drag":await Transfer(m["items"]!.AsArray(),op=="drag");return true;
   default:throw new InvalidOperationException("Неизвестная команда.");
  }
 }
}
