using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class Shelf {
 void TestMixed(string image){
  var movie=Path.Combine(Program.Data,"sample.mp4");
  File.WriteAllBytes(movie,new byte[]{0,0,0,16,102,116,121,112,105,115,111,109,0,0,0,1});
  var a=bridge.TextSnapshot("Первая строка 🌍");
  var b=bridge.TextSnapshot("Вторая строка");
  var photo=bridge.Item(image)!;var video=bridge.Item(movie)!;
  var items=JsonSerializer.SerializeToNode(new[]{photo,a,video,b})!.AsArray();
  var expected="Первая строка 🌍"+Environment.NewLine+"Вторая строка";
  using var native=new NativePaste();
  void Verify(JsonArray rows,string caption,int count){
   var (paths,text)=CollectItems(rows,false);
   var steps=native.Prepare(paths,text);
   if(text!=caption||steps.Length!=2||steps[0].GetText()!=caption||steps[0].ContainsFileDropList()
     ||steps[1].ContainsText()||steps[1].GetFileDropList().Count!=count)
    throw new Exception("Mixed clipboard formats");
  }
  Verify(items,expected,2);
  Verify(JsonSerializer.SerializeToNode(new[]{a,photo})!.AsArray(),"Первая строка 🌍",1);
  Verify(JsonSerializer.SerializeToNode(new[]{video,b})!.AsArray(),"Вторая строка",1);
  var folder=CollectItems(items,true);
  if(folder.files.Length!=4||folder.text!=""||File.ReadAllText(folder.files[1])!="Первая строка 🌍")
   throw new Exception("Folder text snapshots");
  if(native.Prepare(Array.Empty<string>(),expected).Single().GetText()!=expected||
    native.Prepare(new[]{image,movie},"").Single().GetFileDropList().Count!=2)
   throw new Exception("Single-format paste");
  var kit=JsonSerializer.SerializeToNode(bridge.Handle(new JsonObject{["op"]="template-save",
   ["name"]="Mixed",["files"]=items.DeepClone()}))!["template"]!;
  Verify(kit["files"]!.AsArray(),expected,2);
  bridge.Handle(new JsonObject{["op"]="template-delete",["idTemplate"]=kit["id"]!.GetValue<string>()});
 }
}
