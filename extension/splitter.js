(()=>{
 const handle=document.getElementById('shelf-splitter'),main=handle.closest('main'),sidebar=main.querySelector('aside');
 let ratio=.5,revision=0,drag=null,queue=Promise.resolve();
 const normalize=value=>typeof value==='number'&&Number.isFinite(value)?Math.min(.85,Math.max(.15,value)):.5;
 const vertical=()=>document.body?.classList.contains('side-panel')||false;
 function bounds(){
  const sideMode=vertical(),axis=sideMode?'height':'width',box=main.getBoundingClientRect(),side=sidebar.getBoundingClientRect()[axis],grip=handle.getBoundingClientRect()[axis];
  const zoom=main.offsetWidth?box.width/main.offsetWidth:1;
  const available=Math.max(1,box[axis]-side-grip),minimum=Math.min(.5,Math.max(.15,(sideMode?100:150)*zoom/available));
  return {left:(sideMode?box.top:box.left)+side+grip/2,available,minimum};
 }
 function render(){
  handle.setAttribute('aria-orientation',vertical()?'horizontal':'vertical');handle.setAttribute('aria-label',vertical()?'Высота буфера обмена и загрузок':'Ширина буфера обмена и загрузок');
  const {minimum}=bounds(),visible=Math.min(1-minimum,Math.max(minimum,ratio));
  main.style.setProperty('--clips-share',visible+'fr');main.style.setProperty('--downloads-share',(1-visible)+'fr');
  handle.setAttribute('aria-valuenow',String(Math.round(visible*100)));
  handle.setAttribute('aria-valuetext','Буфер обмена: '+Math.round(visible*100)+'%, загрузки: '+Math.round((1-visible)*100)+'%');
 }
 function set(value){ratio=normalize(value);revision++;render()}
 function persist(){
  const layout={ratio},savedRevision=revision;
  queue=queue.catch(()=>{}).then(async()=>{
   try{await request('shelf-layout-save',{layout})}
   catch(error){message(error);if(revision===savedRevision){const saved=await request('shelf-layout-get').catch(()=>null);if(saved){ratio=normalize(saved.ratio);render()}}}
  });
 }
 function finish(cancel=false){
  if(!drag)return false;
  const previous=drag;drag=null;main.classList.remove('resizing');
  if(cancel)set(previous.ratio);else if(ratio!==previous.ratio)persist();
  if(handle.hasPointerCapture(previous.pointerId))handle.releasePointerCapture(previous.pointerId);
  return true;
 }
 handle.addEventListener('pointerdown',event=>{
  if(event.button!==0||busy||drag)return;
  event.preventDefault();
  globalThis.attachBoxCloseFilter?.();
  drag={pointerId:event.pointerId,ratio,startX:vertical()?event.clientY:event.clientX,moved:false};handle.setPointerCapture(event.pointerId);
 });
 handle.addEventListener('pointermove',event=>{
  if(!drag||event.pointerId!==drag.pointerId)return;
  if(!(event.buttons&1)){finish();return}
  const coordinate=vertical()?event.clientY:event.clientX;
  if(!drag.moved){if(Math.abs(coordinate-drag.startX)<3)return;drag.moved=true;main.classList.add('resizing')}
  const {left,available,minimum}=bounds();set(Math.min(1-minimum,Math.max(minimum,(coordinate-left)/available)));
 });
 handle.addEventListener('pointerup',event=>{if(drag?.pointerId===event.pointerId)finish()});
 window.addEventListener('pointerup',event=>{if(drag?.pointerId===event.pointerId)finish()},true);
 handle.addEventListener('pointercancel',()=>finish(true));
 handle.addEventListener('lostpointercapture',()=>finish());
 window.addEventListener('blur',()=>finish());
 globalThis.attachBoxCancelSplitter=()=>finish(true);
 handle.addEventListener('keydown',event=>{
  if(busy||event.ctrlKey||event.metaKey||event.altKey)return;
  const {minimum}=bounds(),current=Math.min(1-minimum,Math.max(minimum,ratio)),step=event.shiftKey ? .1 : .02;
  const next={ArrowLeft:current-step,ArrowRight:current+step,...(vertical()?{ArrowUp:current-step,ArrowDown:current+step}:{}),Home:minimum,End:1-minimum}[event.key];
  if(next===undefined)return;
  event.preventDefault();event.stopPropagation();set(Math.min(1-minimum,Math.max(minimum,next)));persist();
 });
 chrome.storage.onChanged.addListener((changes,area)=>{
  if(area==='local'&&changes.shelfLayout&&!drag){ratio=normalize(changes.shelfLayout.newValue?.ratio);revision++;render()}
 });
 new ResizeObserver(render).observe(main);
 render();const initial=revision;
 request('shelf-layout-get').then(saved=>{if(revision===initial&&!drag){ratio=normalize(saved.ratio);render()}}).catch(message);
})();
