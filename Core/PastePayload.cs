using System.Net;
using System.Text;
using System.Text.Json.Nodes;
namespace AttachBox;

// Platform-independent validation and CF_HTML offsets; used by the Windows
// clipboard adapter and its real .NET regression tests.
public sealed record PasteImage(string Mime,byte[] Bytes);
public sealed record PastePayload(string Text,IReadOnlyList<PasteImage> Images)
{
 public const int Limit=32*1024*1024;
 public static PastePayload Parse(string json)
 {
  var root=JsonNode.Parse(json) as JsonObject??throw new InvalidOperationException("Некорректные данные вставки.");
  var text=Bridge.Str(root,"text");long size=Encoding.UTF8.GetByteCount(text);var images=new List<PasteImage>();
  if(root["files"] is JsonArray files){
   if(files.Count>100)throw new InvalidOperationException("Выберите до 100 изображений.");
   foreach(var node in files){
    if(node is not JsonObject file)throw new InvalidOperationException("Некорректное изображение.");
    string mime=Bridge.Str(file,"mime").ToLowerInvariant();
    if(!new[]{"image/png","image/jpeg","image/gif","image/webp","image/bmp"}.Contains(mime))throw new InvalidOperationException("Этот редактор принимает текст и изображения. Для других файлов используйте загрузку или ссылку.");
    var data=Convert.FromBase64String(Bridge.Str(file,"data"));size+=data.Length;
    if(size>Limit)throw new InvalidOperationException("Для вставки через буфер выберите до 32 МБ.");
    if(data.Length==0)throw new InvalidOperationException("Пустое изображение.");images.Add(new(mime,data));
   }
  }
  if(size>Limit)throw new InvalidOperationException("Для вставки через буфер выберите до 32 МБ.");
  if(text.Length==0&&images.Count==0)throw new InvalidOperationException("Нет данных для вставки.");
  return new(text,images);
 }
 public string Html()
 {
  var fragment=new StringBuilder();
  foreach(var image in Images)fragment.Append("<p><img src=\"data:").Append(image.Mime).Append(";base64,").Append(Convert.ToBase64String(image.Bytes)).Append("\"></p>");
  if(Text.Length>0)fragment.Append("<p>").Append(WebUtility.HtmlEncode(Text).Replace("\r\n","\n").Replace("\n","<br>")).Append("</p>");
  const string prefix="<html><body><!--StartFragment-->",suffix="<!--EndFragment--></body></html>";
  const string pattern="Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
  int start=Encoding.UTF8.GetByteCount(string.Format(pattern,0,0,0,0));
  int begin=start+Encoding.UTF8.GetByteCount(prefix),end=begin+Encoding.UTF8.GetByteCount(fragment.ToString());
  return string.Format(pattern,start,end+Encoding.UTF8.GetByteCount(suffix),begin,end)+prefix+fragment+suffix;
 }
}

public sealed class PasteBuffer
{
 string? session;readonly StringBuilder data=new();DateTime expires;
 public void Start(string id,DateTime now){if(!Guid.TryParse(id,out _))throw new InvalidOperationException("Неверная сессия вставки.");if(session!=null&&now<expires)throw new InvalidOperationException("Дождитесь завершения вставки.");session=id;data.Clear();expires=now.AddSeconds(45);}
 public void Check(string id,DateTime now){if(session!=id||now>=expires)throw new InvalidOperationException("Сессия вставки завершена. Повторите выбор.");}
 public void Append(string id,string part,DateTime now){Check(id,now);if(part.Length>393216||data.Length+part.Length>48*1024*1024)throw new InvalidOperationException("Данные вставки слишком велики.");data.Append(part);}
 public PastePayload Read(string id,DateTime now){Check(id,now);return PastePayload.Parse(data.ToString());}
 public void Clear(){session=null;data.Clear();}
}

public sealed class ClipboardSequenceGuard
{
 readonly Queue<uint> own=new();
 public void Remember(uint sequence){own.Enqueue(sequence);while(own.Count>8)own.Dequeue();}
 public bool Contains(uint sequence)=>own.Contains(sequence);
 public static bool MayRestore(uint current,uint written)=>current==written;
}
