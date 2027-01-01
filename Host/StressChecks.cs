using System.Text.Json.Nodes;
using System.Text.Json;
using AttachBox;
internal sealed partial class Shelf {
 async Task StressChecks(){
  if(!test)throw new InvalidOperationException();
  Hide();
  static void Require(bool ok,string name){if(!ok)throw new Exception(name);}
  static void Reject(Action operation){
   try{operation();}catch(InvalidOperationException){return;}
   throw new Exception("Expected validation failure");
  }
  var dir=Directory.CreateDirectory(Path.Combine(Program.Data,"Stress")).FullName;
  var paths=Enumerable.Range(0,301).Select(i=>Path.Combine(dir,$"Копия {i}.txt")).ToArray();
  foreach(var path in paths)File.WriteAllText(path,"✓");
  Reject(()=>Program.ReadFiles(bridge,paths));
  Reject(()=>Program.ReadFiles(bridge,new[]{Path.Combine(dir,"absent")}));
  var batch=Program.ReadFiles(bridge,paths[..300]);
  Send(new{clips=batch});Send(new{clips=new[]{batch[10],batch[10],batch[11]}});
  var saved=ReadState(StateFile)["clips"]!.AsArray();
  Require(saved.Count==300&&saved[0]!["path"]!.GetValue<string>()==paths[10]&&saved[1]!["path"]!.GetValue<string>()==paths[11],"batch order");
  Require(saved.Select(x=>x!["path"]!.GetValue<string>()).Distinct().Count()==300,"unique");
  foreach(var item in Clips)item!["stamp"]=Now-86400001;
  Prune();Require(Clips.Count==0,"expiry");
  Reject(()=>bridge.TextSnapshot(new string('я',524289)));
  Reject(()=>bridge.History.Update(new JsonObject{["retentionMs"]=1L}));
  Reject(()=>bridge.Handle(new JsonObject{["op"]="template-save",["name"]=" "}));
  var text=bridge.TextSnapshot(new string('я',524288));
  Require(new FileInfo((string)text["path"]!).Length==1048576,"UTF-8 limit");
  using(var bmp=new Bitmap(3840,2160)){
   using(var g=Graphics.FromImage(bmp))g.Clear(Color.Green);
   using var png=await Task.Run(()=>Program.EncodeImage(bmp));
   png.Position=0;var data=new DataObject();data.SetData("PNG",false,png);
   using var read=ClipboardImages.ReadManaged(data);
   Require(read?.Width==3840&&read.Height==2160,"4K PNG");
  }
  var big=Path.Combine(dir,"large.bin");
  using(var file=File.Create(big))file.SetLength(256L*1024*1024+1);
  try{
   var row=bridge.Item(big)!;
   Reject(()=>bridge.Handle(JsonSerializer.SerializeToNode(new{op="template-save",name="Limit",files=new[]{row}})!.AsObject()));
  }finally{File.Delete(big);}
  var bad=Path.Combine(dir,"bad.json");File.WriteAllText(bad,"{\"clips\":[{}]}");
  try{ReadState(bad);throw new Exception("Broken state accepted");}catch(JsonException){}
  await Dispatch(new JsonObject{["op"]="clear"});
  Require(File.Exists(paths[0])&&ReadState(StateFile)["clips"]!.AsArray().Count==0,"clear persisted");
 }
}
