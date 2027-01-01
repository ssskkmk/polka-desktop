using System.Text.Json;
using System.Reflection;

// Local-only metadata. Never record image bytes, text, file names or paths.
internal static class ClipboardTrace
{
 static readonly Queue<object> recent=new();
 public static readonly string Folder=Path.Combine(Program.Data,"diagnostics");
 public static void Export(string path)=>File.WriteAllText(path,JsonSerializer.Serialize(new {version=Assembly.GetExecutingAssembly().GetName().Version?.ToString(3),contentsRecorded=false,events=recent.ToArray()},new JsonSerializerOptions{WriteIndented=true}));
 public static void Write(uint sequence,string stage,object? detail=null){
  try{
   recent.Enqueue(new {utc=DateTime.UtcNow,sequence,stage,detail});while(recent.Count>40)recent.Dequeue();
   if(stage is "observed" or "managed_scan_complete" or "files_sent" or "internal_ignored" or "image_decoded")return;
   Directory.CreateDirectory(Folder);var path=Path.Combine(Folder,"clipboard-latest.json");var temp=path+"."+Environment.ProcessId+".tmp";
   File.WriteAllText(temp,JsonSerializer.Serialize(new {version=Assembly.GetExecutingAssembly().GetName().Version?.ToString(3),contentsRecorded=false,events=recent.ToArray()},new JsonSerializerOptions{WriteIndented=true}));File.Move(temp,path,true);
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
}
