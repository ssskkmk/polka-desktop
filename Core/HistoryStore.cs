using System.Text.Json;
using System.Text.Json.Nodes;
namespace AttachBox;
public sealed record HistoryPolicy(long retentionMs=86400000);
public sealed class HistoryStore(string cache)
{
 readonly object gate=new();HistoryPolicy? current;
 string FilePath=>Path.Combine(cache,"history.json");
 public HistoryPolicy Read(){lock(gate){
  if(current!=null)return current;
  try{var saved=JsonSerializer.Deserialize<HistoryPolicy>(File.ReadAllText(FilePath));current=saved!=null&&ValidRetention(saved.retentionMs)?saved:new();}
  catch(FileNotFoundException){current=new();}catch(DirectoryNotFoundException){current=new();}catch(JsonException){current=new();}catch(IOException){current=new();}catch(UnauthorizedAccessException){current=new();}
  return current;
 }}
 public static bool ValidRetention(long value)=>value is 900000 or 3600000 or 21600000 or 86400000;
 public HistoryPolicy Update(JsonObject message){lock(gate){
  var old=Read();long retention=old.retentionMs;
  if(message.ContainsKey("retentionMs")){if(message["retentionMs"] is not JsonValue number||!number.TryGetValue<long>(out retention)||!ValidRetention(retention))throw new InvalidOperationException("Некорректный срок хранения истории.");}
  var next=new HistoryPolicy(retention);Directory.CreateDirectory(cache);
  var temporary=FilePath+"."+Guid.NewGuid()+".tmp";try{File.WriteAllText(temporary,JsonSerializer.Serialize(next));File.Move(temporary,FilePath,true);}finally{if(File.Exists(temporary))File.Delete(temporary);}
  current=next;return next;
 }}
}
