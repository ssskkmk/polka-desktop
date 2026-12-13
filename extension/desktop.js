(()=>{
 const waiting=new Map();let seq=0;
 chrome.runtime={sendMessage(data){
  return new Promise((resolve,reject)=>{
   const ticket=++seq;
   waiting.set(ticket,resolve);
   chrome.webview.postMessage({...data,ticket});
  });
 }};
 let motion;
 const listeners=[];
 chrome.storage={onChanged:{addListener:fn=>listeners.push(fn)}};
 chrome.webview.addEventListener('message',async ({data})=>{
  if(data.enter||data.leave){
   motion?.cancel();
   if(!matchMedia('(prefers-reduced-motion: reduce)').matches){
    const show=[{opacity:0,transform:'scale(.985)'},{opacity:1,transform:'none'}];
    motion=document.body.animate(data.enter?show:show.reverse(),{
     duration:data.enter?340:data.quick?125:210,
     easing:data.enter?'cubic-bezier(.2,.72,.24,1)':'ease-in',fill:data.enter?'none':'forwards'
    });
   }
  }
  if(data.refresh){listeners.forEach(fn=>fn({clips:true},'local'));return}
  if(data.open){selected.clear();await load();await loadTemplates();return}
  if(data.errorText){message(Error(data.errorText));return}
  waiting.get(data.ticket)?.(data);waiting.delete(data.ticket);
 });
})();
