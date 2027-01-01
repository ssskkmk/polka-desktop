(()=>{
 const waiting=new Map();let seq=0;
 chrome.runtime={sendMessage(data){
  return new Promise((resolve,reject)=>{
   const ticket=++seq;
   waiting.set(ticket,resolve);
   chrome.webview.postMessage({...data,ticket});
  });
 }};
 globalThis.panelVisible=true;
 const listeners=[];
 chrome.storage={onChanged:{addListener:fn=>listeners.push(fn)}};
 chrome.webview.addEventListener('message',async ({data})=>{
  if(typeof data.winterVisible==='boolean')globalThis.panelVisible=data.winterVisible;
  if(data.refresh){listeners.forEach(fn=>fn({clips:true},'local'));return}
  if(data.open){if(selected.size){selected.clear();syncSelection()}try{await Promise.all([load(),loadTemplates()])}catch(e){message(e)}return}
  if(data.errorText){message(Error(data.errorText));return}
  waiting.get(data.ticket)?.(data);waiting.delete(data.ticket);
 });
})();
