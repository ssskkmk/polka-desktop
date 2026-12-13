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
   foreach(var row in rows.Reverse()){
    string path=row!["path"]!.GetValue<string>();
    for(int i=Clips.Count-1;i>=0;i--)if(Clips[i]!["path"]!.GetValue<string>()==path)Clips.RemoveAt(i);
    var copy=row.DeepClone();copy["key"]="c:"+path;Clips.Insert(0,copy);
   }
   Prune();Save();
  }
  if(Visible)Post(new {refresh=true});
 }
 [DllImport("shell32.dll")]static extern int SHGetKnownFolderPath(in Guid id,uint flags,IntPtr token,[MarshalAs(UnmanagedType.LPWStr)]out string path);
 List<object> Downloads(long since,HashSet<string> hiddenKeys){
  var list=new List<object>();
  string folder=Path.Combine(Program.Data,"Downloads");
  if(!test&&SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"),0,0,out folder)!=0)return list;
  if(!Directory.Exists(folder))return list;
  var hidden=hiddenKeys;
  foreach(var f in new DirectoryInfo(folder).EnumerateFiles().Where(f=>(f.Attributes&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))==0).OrderByDescending(f=>f.CreationTimeUtc)){
   var stamp=new DateTimeOffset(f.CreationTimeUtc).ToUnixTimeMilliseconds();
   if(stamp<=since||list.Count>=300)break;
   var key="d:"+stamp+":"+f.FullName;
   if(hidden.Contains(key)||new[]{".part",".crdownload",".tmp",".download"}.Contains(f.Extension.ToLowerInvariant()))continue;
   list.Add(new{key,path=f.FullName,name=f.Name,size=f.Length,stamp});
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
    var downloads=await Task.Run(()=>Downloads(since,hidden));
    return new{clips=Clips,downloads,ready=true,privacy,clipboardError=captureError};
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
    Clips.Clear();Hidden.Clear();state["cutoff"]=Now;captureError=null;Save();
    foreach(var pattern in new[]{"Текст-*.txt","Снимок-*.png"})
     foreach(var file in Directory.EnumerateFiles(bridge.Cache,pattern))File.Delete(file);
    return true;
   case "remove":
    var key=Str(m,"key");
    if(key.StartsWith("d:")){Hidden.Add(key);if(Hidden.Count>600)Hidden.RemoveAt(0);}
    else for(int i=Clips.Count-1;i>=0;i--)if(Clips[i]!["key"]!.GetValue<string>()==key)Clips.RemoveAt(i);
    Save();return true;
   case "thumb":return await Task.Run(()=>bridge.Handle(m,thumbnail));
   case "template-list":return Templates();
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


