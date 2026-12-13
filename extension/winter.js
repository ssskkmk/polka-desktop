(()=>{
 const button=el('winter-toggle'),body=document.body;
 const layer=document.createElement('div');
 layer.id='snowfall';layer.setAttribute('aria-hidden','true');
 body.append(layer);
 // Fixed paths keep the decoration stable when the shelf changes size.
 for(let i=0;i<34;i++){
  const flake=document.createElement('span');
  flake.textContent=i%3===0?'❄':'•';
  const duration=14+(i*7%13);
  flake.style.cssText='left:'+((i*61.803+4)%100)+'%;font-size:'+(i%3===0?9+i%5:5+i%4)+'px;--drift:'+((i*31)%59-29)+'px;--alpha:'+(0.22+(i*13%26)/100)+';animation-duration:'+duration+'s;animation-delay:-'+((Math.sin((i+7)*347.71)*10000%1+1)%1*duration)+'s';
  layer.append(flake);
 }
 function apply(enabled){
  body.classList.toggle('winter',enabled);
  button.setAttribute('aria-pressed',String(enabled));
  button.title=(enabled?'Выключить':'Включить')+' новогодний режим';
 }
 let pending=false;
 button.onclick=async()=>{
  if(pending)return;
  pending=true;
  const previous=body.classList.contains('winter');
  apply(!previous);
  try{apply(await request('winter-set',{enabled:!previous}))}
  catch(error){apply(previous);message(error)}
  finally{pending=false}
 };
 chrome.webview.addEventListener('message',({data})=>{
  if(typeof data.winterVisible==='boolean')layer.hidden=!data.winterVisible;
  if(data.enter)layer.hidden=false;
  if(data.leave)layer.hidden=true;
 });
 request('winter-get').then(active=>{if(!pending)apply(active)}).catch(message);
})();
