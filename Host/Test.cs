using Microsoft.Web.WebView2.Core;
using System.Text.Json.Nodes;
using AttachBox;
internal sealed partial class Shelf {
 async Task Test(){
  async Task Check(string expr){
   for(int i=0;i<50;i++){
    if(await web.ExecuteScriptAsync("Boolean("+expr+")")=="true")return;
    await Task.Delay(100);
   }
   throw new Exception(expr+" failed: "+await web.ExecuteScriptAsync("[innerWidth,innerHeight,document.documentElement.style.zoom,el('status').innerText,el('settings-feedback').innerText]"));
  }
  async Task Capture(string name){
   await Task.Delay(420);
   using var f=File.Create(name+".png");
   await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,f);
  }
  await Check("shelfItems?.ready");
  await Check("document.querySelector('#clips .empty') && document.querySelector('#downloads .empty')");
  await web.ExecuteScriptAsync("window.testList=request;request=(op,args)=>op==='list'?new Promise(r=>window.finishTest=r):testList(op,args);load()");
  await Check("el('status').textContent.includes('Обновляю')");
  await web.ExecuteScriptAsync("request=testList;finishTest(shelfItems)");
  await Check("!el('status').textContent.includes('Обновляю')");
  Send(new{clipboardError="Буфер обмена занят"});
  await Check("document.body.classList.contains('error') && el('status').textContent.includes('занят')");
  await Check("document.documentElement.dataset.design==='glass'");
  if(design!="glass"||corner!=22)throw new Exception("Default glass theme");
  RegisterOpening(new JsonObject{["alt"]=true,["shift"]=true,["ctrl"]=true,["code"]="KeyV"});
  if(!UnregisterHotKey(Handle,opening))throw new Exception("Hotkey");
  opening=0;
  var directory=Directory.CreateDirectory(Path.Combine(Program.Data,"Downloads")).FullName;
  var sample=Path.Combine(directory,"Отчёт.csv");File.WriteAllText(sample,"a,b");
  File.WriteAllText(Path.Combine(directory,"Список.txt"),"пример");
  var clip=bridge.TextSnapshot("Отправляю документы по вашему запросу.");
  Send(new{clips=new[]{clip,bridge.Item(sample)}});
  await Check("document.querySelectorAll('#clips .card').length===2");
  await Check("document.querySelectorAll('#downloads .card').length===2");
  await web.ExecuteScriptAsync("window.firstTestCard=el('clips').firstChild;window.reloaded=false;load().then(()=>window.reloaded=true)");
  await Check("reloaded && firstTestCard===el('clips').firstChild && !document.body.classList.contains('error')");
  await web.ExecuteScriptAsync("document.querySelectorAll('#clips input').forEach(x=>x.click())");
  await Check("selected.size===2 && !el('send').disabled");
  await web.ExecuteScriptAsync("el('deselect').click()");
  await Check("selected.size===0");
  var image=Path.Combine(Program.Data,"sample.png");
  using(var bmp=new Bitmap(12,12))bmp.Save(image,System.Drawing.Imaging.ImageFormat.Png);
  TestMixed(image);
  var data=new DataObject();paste.AddFormats(data,new[]{image},"проверка");
  if(!data.ContainsImage()||!data.ContainsFileDropList()||!data.ContainsText(TextDataFormat.Html)||data.GetText()!="проверка")throw new Exception("Formats");
  await web.ExecuteScriptAsync("document.querySelector('[data-design=ide]').click()");
  const string aligned="Math.abs(document.querySelector('#clips .item').getBoundingClientRect().top-document.querySelector('#downloads .item').getBoundingClientRect().top)<0.5";
  await Check(aligned);
  var baseline=await web.ExecuteScriptAsync("innerHeight-document.querySelector('#clips .item').getBoundingClientRect().top");
  async Task CheckStartupPosition(){
   await web.ExecuteScriptAsync("document.querySelector('.settings-content').scrollTop=10000");
   await Check("(()=>{const box=el('start-with-windows').getBoundingClientRect(),panel=el('settings-panel').getBoundingClientRect();return box.top>el('history-retention-toggle').getBoundingClientRect().bottom && box.bottom<=panel.bottom && box.top>=panel.top && document.querySelector('.settings-content label:last-of-type').contains(el('start-with-windows'))})()");
  }
  await Check("el('winter-toggle').getAttribute('aria-pressed')==='true' && getComputedStyle(el('snowfall')).pointerEvents==='none'");
  await web.ExecuteScriptAsync("el('winter-toggle').click()");
  await Check("!document.body.classList.contains('winter')");
  await Task.Delay(150);
  if(JsonNode.Parse(File.ReadAllText(StateFile))!["winter"]!.GetValue<bool>())throw new Exception("Winter off");
  await web.ExecuteScriptAsync("el('winter-toggle').click()");
  await Check("el('winter-toggle').getAttribute('aria-pressed')==='true'");
  await Task.Delay(150);
  if(!JsonNode.Parse(File.ReadAllText(StateFile))!["winter"]!.GetValue<bool>())throw new Exception("Winter on");
  const string fits="['winter-toggle','settings-toggle','close'].every(id=>{const r=el(id).getBoundingClientRect();return r.width>0&&r.right<=innerWidth&&r.top>=0})&&el('winter-toggle').getBoundingClientRect().right<=el('settings-toggle').getBoundingClientRect().left";
  await Check(fits);
  await Capture("panel");
  await web.ExecuteScriptAsync("el('settings-toggle').click()");
  await Task.Delay(420);
  await CheckStartupPosition();
  await Capture("startup-bottom");
  await web.ExecuteScriptAsync("el('settings-close').click()");
  await Task.Delay(280);
  async Task TestSplitter(string style){
   await web.ExecuteScriptAsync("el('clips-count').textContent='300';el('downloads-count').textContent='300'");
   var point=JsonNode.Parse(await web.ExecuteScriptAsync("(()=>{const b=el('shelf-splitter').getBoundingClientRect();return [b.x+b.width/2,b.y+b.height/2,innerWidth]})()"))!;
   double x=point[0]!.GetValue<double>(),y=point[1]!.GetValue<double>(),w=point[2]!.GetValue<double>();
   async Task Mouse(string type,double pos){
    var args=new{type,x=pos,y,button="left",buttons=type=="mouseReleased"?0:1,clickCount=1};
    await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",System.Text.Json.JsonSerializer.Serialize(args));
   }
   await Mouse("mousePressed",x);
   foreach(double ratio in new[]{.02,.27,.3,.34,.36,.4,.42,.45,.5,.75,.9,.98,.02}){
    await Mouse("mouseMoved",w*ratio);
    await Task.Delay(30);
    var result=await web.ExecuteScriptAsync("""
    [...document.querySelectorAll('main>section>h2')].every(h=>{
     const r=h.getBoundingClientRect();
     const kids=[...h.children].map(c=>c.getBoundingClientRect()).filter(b=>b.width>0);
     return kids.every((b,i)=>b.left>=r.left-1&&b.right<=r.right+1&&(!i||b.left>=kids[i-1].right-1));
    })
    """);
    if(result!="true")throw new Exception("Heading overflow "+style+" "+ratio);
   }
   await Mouse("mouseReleased",w*.02);
   await Check("Number(el('shelf-splitter').getAttribute('aria-valuenow'))<25 && el('clip-filter-toggle').offsetWidth>=23");
   await Capture(style+"-narrow");
   await web.ExecuteScriptAsync("el('clip-filter-toggle').click()");
   await Check("el('clip-filter-menu').offsetHeight>0");
   await web.ExecuteScriptAsync("closeClipFilter();el('shelf-splitter').dispatchEvent(new KeyboardEvent('keydown',{key:'End'}))");
   await Capture(style+"-wide");
   await web.ExecuteScriptAsync("el('shelf-splitter').dispatchEvent(new KeyboardEvent('keydown',{key:'Home'}));");
   var grip=JsonNode.Parse(await web.ExecuteScriptAsync("el('shelf-splitter').getBoundingClientRect().x+3"))!.GetValue<double>();
   await Mouse("mousePressed",grip);await Mouse("mouseMoved",x);await Mouse("mouseReleased",x);
   await web.ExecuteScriptAsync("renderShelf()");
  }
  await TestSplitter("basic");
  await web.ExecuteScriptAsync("el('templates-toggle').click(); el('template-name').value='Документы';addDraftFiles(shelfItems.clips);el('template-save').click()");
  await Check("templates.length===1 && draft.id && !templateWorking");
  if(Templates()[0]!["files"]![1]!["name"]!.GetValue<string>()!="Отчёт.csv")throw new Exception("Template");
  await Check("drawerOffset===0");
  await Check(aligned);
  await Check($"Math.abs(innerHeight-document.querySelector('#clips .item').getBoundingClientRect().top-({baseline}))<1");
  await Check("el('template-save').getBoundingClientRect().bottom<document.querySelector('main').getBoundingClientRect().top");
  await Capture("templates");
  await web.ExecuteScriptAsync("el('templates-close').click();document.querySelector('[data-design=glass]').click()");
  await Check("el('templates-workspace').hidden && drawerOffset===1");await Task.Delay(160);
  if(Bounds!=destination||corner!=22||design!="glass")throw new Exception($"Glass bounds {Bounds} {destination} {corner} {design}");
  await Capture("glass");
  await web.ExecuteScriptAsync("el('panel-scale').value='105';el('panel-scale').dispatchEvent(new Event('change'))");
  await Check("Math.abs(parseFloat(document.documentElement.style.zoom)-1.05)<.001 && Math.abs(innerWidth-1176)<2");
  await Task.Delay(280);
  await TestSplitter("glass");
  await web.ExecuteScriptAsync("el('panel-scale').value='100';el('panel-scale').dispatchEvent(new Event('change'))");
  await Check("Math.abs(parseFloat(document.documentElement.style.zoom)-1)<.001");

  var entering=Animate(OffsetBounds(14),destination,155);
  await Task.Delay(45);
  await Dismiss();await entering;
  if(Visible||Bounds!=destination)throw new Exception("Interrupted animation");
  Show();
  Post(new{enter=true});
  await web.ExecuteScriptAsync("document.querySelector('[data-design=ide]').click()");
  await Check("document.documentElement.dataset.design==='ide'");
  await Task.Delay(420);
  if(design!="ide"||corner!=8)throw new Exception("Basic theme");
  await web.ExecuteScriptAsync("el('settings-toggle').click();document.querySelector('[data-design=glass]').click();document.querySelector('[data-placement=left]').click()");
  await Check("document.body.classList.contains('side-panel') && innerHeight>500");
  await Check("!el('start-with-windows').disabled && !el('start-with-windows').checked");
  await web.ExecuteScriptAsync("el('start-with-windows').click()");
  await Check("!el('start-with-windows').disabled && el('start-with-windows').checked");
  if(!StartupEnabled())throw new Exception("Startup command missing");
  await CheckStartupPosition();
  await Capture("settings");
  await web.ExecuteScriptAsync("el('settings-close').click()");
  await Task.Delay(320);
  await web.ExecuteScriptAsync("el('settings-toggle').click()");
  await Check("!el('start-with-windows').disabled && el('start-with-windows').checked");
  await web.ExecuteScriptAsync("el('start-with-windows').click()");
  await Check("!el('start-with-windows').disabled && !el('start-with-windows').checked");
  if(StartupEnabled())throw new Exception("Startup command retained");
  await web.ExecuteScriptAsync("el('settings-close').click();");
  await Task.Delay(320);
  await Check(fits);
  await Capture("side");
  if(Bounds!=destination)throw new Exception("Placement");
  await web.ExecuteScriptAsync("document.querySelector('[data-theme=light]').click();document.querySelector('[data-placement=center]').click()");
  await Task.Delay(420);
  await Capture("light");
  await web.ExecuteScriptAsync("document.querySelector('[data-placement=left]').click()");
  await Task.Delay(300);
  if(Bridge.Str(Settings,"placement")!="left")throw new Exception("Settings");
  await Dispatch(new JsonObject{["op"]="privacy-save",["patch"]=new JsonObject{["retentionMs"]=900000L}});
  if(new HistoryStore(bridge.Cache).Read().retentionMs!=900000)throw new Exception("Retention");
  await Dispatch(new JsonObject{["op"]="clear"});
  if(Clips.Count!=0||Templates().Count!=1||!File.Exists(sample))throw new Exception("Clear");
  var materials=Directory.GetFiles(directory).Select(f=>bridge.Item(f)).ToArray();
  var save=System.Text.Json.JsonSerializer.SerializeToNode(new{op="template-save",name="Участникам",files=materials,shortcut=new{ctrl=false,alt=true,shift=true,meta=false,code="Digit1",label="Alt+Shift+1"}})!.AsObject();
  await Dispatch(save);
  var reopened=System.Text.Json.JsonSerializer.SerializeToNode(new Bridge().Handle(new JsonObject{["op"]="template-list"}))!["templates"]!.AsArray();
  var kit=reopened.Single(t=>t!["name"]!.GetValue<string>()=="Участникам")!;
  var copies=kit["files"]!.AsArray().Select(f=>f!["path"]!.GetValue<string>()).ToArray();
  if(copies.Length!=2||copies.Any(f=>!File.Exists(f)||File.ReadAllText(f)!=File.ReadAllText(Path.Combine(directory,Path.GetFileName(f)))))throw new Exception("Saved kit");
  var batch=new DataObject();paste.AddFormats(batch,copies,"");
  if(batch.GetFileDropList().Count!=2||kit["shortcut"]!["code"]!.GetValue<string>()!="Digit1")throw new Exception("Kit formats");
  await StressChecks();
  File.WriteAllText("test-result.txt","PASS mixed paste / template captions / folder / empty / loading / error recovery / reuse / selection / 300 files / 4K PNG / limits / expiry / persistence / saved file kit / winter / startup position / startup / splitter / motion / glass / Ctrl+Shift+Alt+V registration / formats / UI / history / templates / layout / retention / clear");
 }
}








