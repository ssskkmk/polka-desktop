const el=id=>document.getElementById(id);
const token=location.hash.slice(1).split('&')[0];
const autoTemplate=new URLSearchParams(location.hash.slice(1).split('&').slice(1).join('&')).get('template');
const silentTemplate=new URLSearchParams(location.hash.slice(1).split('&').slice(1).join('&')).get('silent')==='1';
let busy=false,version=0;
const selected=new Map();
const cards=new Set();
async function request(op,fields={}){
 let timer;
 try{
  if(['close','attach'].includes(op))await globalThis.attachBoxWaitForKeys?.();
  const heldKeys=['close','attach'].includes(op)?[...(globalThis.attachBoxPressedKeys||[])]:undefined;
  const response=chrome.runtime.sendMessage({op,token,...fields,heldKeys});
  const r=await Promise.race([response,new Promise((_,reject)=>{timer=setTimeout(()=>reject(Error('Ожидание прервано. Проверьте результат в выбранном окне.')),op==='template-save'?90000:30000)})]);
  if(!r)throw Error('Связь с приложением потеряна. Закройте полку и откройте её заново.');
  if(r.error||r.value?.error)throw Error(r.error||r.value.error);
  return r.value;
 }finally{clearTimeout(timer)}
}
function status(text){el('status').textContent=text||'Готово к прикреплению';document.body.classList.remove('error')}
function message(e){const text=e.message||String(e);status(text);document.body.classList.add('error');if(silentTemplate)request('silent-error',{message:text}).catch(()=>{})}
const known={png:'image/png',jpg:'image/jpeg',jpeg:'image/jpeg',gif:'image/gif',webp:'image/webp',pdf:'application/pdf',txt:'text/plain',log:'text/plain',zip:'application/zip',json:'application/json',doc:'application/msword',docx:'application/vnd.openxmlformats-officedocument.wordprocessingml.document',xls:'application/vnd.ms-excel',xlsx:'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',ppt:'application/vnd.ms-powerpoint',pptx:'application/vnd.openxmlformats-officedocument.presentationml.presentation',csv:'text/csv',rtf:'application/rtf',md:'text/markdown',bmp:'image/bmp',svg:'image/svg+xml',avif:'image/avif',heic:'image/heic',heif:'image/heif',mp4:'video/mp4',webm:'video/webm',mov:'video/quicktime',mp3:'audio/mpeg',wav:'audio/wav'};
const itemKey=item=>item.path||item.key;
const shelfDrag=globalThis.shelfDrag=createShelfDrag({request,key:itemKey,selected:()=>selected,busy:()=>busy||templateWorking,canDrag:()=>el('templates-workspace').hidden,token,status,error:message,mime:item=>known[item.name.split('.').pop().toLowerCase()]||'application/octet-stream'});
function syncSelection(){
 const count=selected.size;
 document.body.classList.toggle('has-selection',count>0);
 el('selection-tools').hidden=!count;
 el('selected-count').textContent='Выбрано: '+count;
 el('send-count').textContent=count;
 el('send').setAttribute('aria-label','Отправить выбранные файлы: '+count);
 el('send').disabled=busy||!count;
 el('selection-size').textContent=size([...selected.values()].reduce((sum,item)=>sum+(item.size||0),0));
 for(const row of cards){
  const checked=selected.has(itemKey(row.item));
  if(row.check.checked!==checked)row.check.checked=checked;row.card.classList.toggle('selected',checked);
  const label=(count?'Выбрать или снять выбор: ':!el('templates-workspace').hidden?'Добавить в шаблон: ':'Прикрепить: ')+row.item.name;
  if(row.btn.getAttribute('aria-label')!==label)row.btn.setAttribute('aria-label',label);
 }
}
function toggle(item){if(busy)return;const key=itemKey(item);selected.has(key)?selected.delete(key):selected.set(key,item);syncSelection()}
function setBusy(value){
 if(value)finishTemplateDrag();
 busy=value;document.body.classList.toggle('busy',value);
 for(const button of document.querySelectorAll('button,input'))button.disabled=value;
 syncSelection();
}
async function attachMany(entries){
 if(busy||shelfDrag.active||!entries.length)return;
 setBusy(true);
 try{await attachBoxWaitForKeys();await request('paste',{items:entries.map(x=>x.item)});selected.clear()}
 catch(e){message(e)}finally{setBusy(false)}
}
function attach(item,file){return attachMany([{item,file}])}
function size(n){return n<1024?n+' Б':n<1048576?Math.round(n/1024)+' КБ':(n/1048576).toFixed(1)+' МБ'}
// One drag controller per panel. Every exit path releases capture and UI state.
let templateDrag=null,suppressedDragClick=null,dragClickTimer;
function dragInside(x,y){
 if(el('templates-workspace').hidden||!Number.isFinite(x)||!Number.isFinite(y))return false;
 const rect=el('template-drop').getBoundingClientRect();return x>=rect.left&&x<=rect.right&&y>=rect.top&&y<=rect.bottom;
}
function finishTemplateDrag(event=null,cancel=true){
 const state=templateDrag;if(!state)return false;
 templateDrag=null;clearInterval(state.watchdog);
 // Set state to null before releasePointerCapture: lostpointercapture may fire here.
 try{if(state.button.hasPointerCapture?.(state.pointerId))state.button.releasePointerCapture(state.pointerId)}catch{}
 state.ghost?.remove();state.card.classList.remove('dragging');el('template-drop').classList.remove('drag-over');
 if(state.moved){
  suppressedDragClick=state.button;clearTimeout(dragClickTimer);
  dragClickTimer=setTimeout(()=>{suppressedDragClick=null},400);
  if(!cancel&&event&&dragInside(event.clientX,event.clientY)&&!busy&&!templateWorking)addDraftFiles(state.files);
 }
 return true;
}
function moveTemplateDrag(event){
 const state=templateDrag;if(!state||event.pointerId!==state.pointerId)return;
 if(event.buttons===0){finishTemplateDrag(event,false);return}
 if((event.buttons&1)===0){finishTemplateDrag();return}
 if(!state.moved&&Math.hypot(event.clientX-state.x,event.clientY-state.y)<6)return;
 if(!state.moved){
  state.moved=true;state.card.classList.add('dragging');
  state.ghost=document.createElement('span');state.ghost.className='template-drag-ghost';
  state.ghost.textContent=state.files.length>1?'＋ '+state.files.length+' файла':'＋ '+state.item.name;document.body.append(state.ghost);
  try{state.button.setPointerCapture(event.pointerId);state.captured=state.button.hasPointerCapture?.(event.pointerId)||false}catch{}
  // Some browser/window transitions lose pointerup. Watch only capture state,
  // never poll the page DOM or retain a ghost after its source disappears.
  state.watchdog=setInterval(()=>{
   if(templateDrag!==state)return;
   if(!state.button.isConnected||document.hidden||state.captured&&!state.button.hasPointerCapture?.(state.pointerId))finishTemplateDrag();
  },250);
 }
 event.preventDefault();
 const zoom=Number(document.documentElement.style.zoom)||1;
 state.ghost.style.left=Math.min((event.clientX+12)/zoom,Math.max(0,innerWidth/zoom-260))+'px';
 state.ghost.style.top=Math.min((event.clientY+12)/zoom,Math.max(0,innerHeight/zoom-35))+'px';
 el('template-drop').classList.toggle('drag-over',dragInside(event.clientX,event.clientY));
}
function installTemplateDrag(button,card,item){
 button.draggable=false;shelfDrag.watch(button,card,item);button.addEventListener('dragstart',event=>event.preventDefault());
 button.addEventListener('click',event=>{
  if(suppressedDragClick===button){event.preventDefault();event.stopImmediatePropagation();suppressedDragClick=null;clearTimeout(dragClickTimer)}
 },true);
 button.addEventListener('pointerdown',event=>{
  // Ordinary attachment clicks must never become a custom drag.
  button.draggable=false;
  if(event.button!==0||busy||templateWorking||el('templates-workspace').hidden)return;
  finishTemplateDrag();suppressedDragClick=null;clearTimeout(dragClickTimer);
  templateDrag={x:event.clientX,y:event.clientY,pointerId:event.pointerId,button,card,item,files:selected.has(itemKey(item))?[...selected.values()]:[item],moved:false};
 });
 button.addEventListener('lostpointercapture',event=>{if(templateDrag?.pointerId===event.pointerId)finishTemplateDrag()});
}
document.addEventListener('pointermove',moveTemplateDrag,{capture:true,passive:false});
document.addEventListener('pointerup',event=>{if(templateDrag?.pointerId===event.pointerId)finishTemplateDrag(event,false)},true);
document.addEventListener('pointercancel',event=>{if(templateDrag?.pointerId===event.pointerId)finishTemplateDrag()},true);
document.addEventListener('pointerout',event=>{if(!event.relatedTarget&&templateDrag?.pointerId===event.pointerId)finishTemplateDrag()},true);
window.addEventListener('blur',()=>finishTemplateDrag());
window.addEventListener('pagehide',()=>finishTemplateDrag());
document.addEventListener('visibilitychange',()=>{if(document.hidden)finishTemplateDrag()});

const previews=new WeakMap(),rails=new Map();
function render(id,items){
 let observer=rails.get(id);
 if(!observer){
  observer=new IntersectionObserver(entries=>{
   for(const e of entries){
    if(!e.isIntersecting||!e.target.isConnected)continue;
    observer.unobserve(e.target);
    const {thumb,path}=previews.get(e.target);
    request('thumb',{path}).then(r=>{
     if(!thumb.isConnected)return;
     const img=new Image();img.draggable=false;img.src='data:image/png;base64,'+r.data;thumb.replaceChildren(img);
    }).catch(()=>{});
   }
  },{root:el(id)});
  rails.set(id,observer);
 }
 observer.disconnect();
 const rail=el(id);rail.replaceChildren();el(id+'-count').textContent=items.length;
 if(!items.length){const empty=document.createElement('span');empty.className='empty';empty.textContent=id==='clips'?'Скопируйте текст, фото или файл через Ctrl+C':'За выбранный период загрузок нет';rail.append(empty);return}
 for(const item of items){
  const card=document.createElement('div');card.className='card';
  const btn=document.createElement('button');btn.className='item';btn.title=item.name;
  const thumb=document.createElement('span');thumb.className='thumb';
  const isText=item.kind==='text',ext=item.name.split('.').pop().toLowerCase();thumb.textContent=isText?(item.preview||item.name):ext.length<7?ext.toUpperCase():'ФАЙЛ';if(isText){thumb.classList.add('text-preview');card.classList.add('text-card');btn.title=item.preview||item.name}
  const name=document.createElement('span');name.className='name';name.textContent=item.name;
  const meta=document.createElement('span');meta.className='meta';meta.textContent=(isText?'Текст · ':'')+size(item.size);
  btn.append(thumb,name,meta);btn.onclick=()=>selected.size?toggle(item):!el('templates-workspace').hidden?addDraftFiles([item]):attach(item);
  const choose=document.createElement('label');choose.className='choose';choose.title='Выбрать '+item.name;
  const check=document.createElement('input');check.type='checkbox';check.setAttribute('aria-label','Выбрать '+item.name);check.onchange=()=>toggle(item);choose.append(check);
  const remove=document.createElement('button');remove.className='remove';remove.innerHTML='<span class="close-glyph" aria-hidden="true"></span>';remove.title='Убрать из истории';remove.setAttribute('aria-label','Убрать '+item.name);
  remove.onclick=async()=>{if(busy)return;try{await request('remove',{key:item.key});await load()}catch(e){message(e)}};
  installTemplateDrag(btn,card,item);
  card.append(btn,choose,remove);rail.append(card);cards.add({item,card,btn,check});
  if(!isText&&['png','jpg','jpeg','gif','bmp'].includes(ext)&&item.size<16000000){
   previews.set(card,{thumb,path:item.path});observer.observe(card);
  }
 }
}
let clipboardFilter='all',shelfItems=null;
function closeClipFilter(focus=false){
 const menu=el('clip-filter-menu');if(menu.hidden)return false;
 menu.hidden=true;el('clip-filter-toggle').setAttribute('aria-expanded','false');
 if(focus)el('clip-filter-toggle').focus({preventScroll:true});return true;
}
globalThis.attachBoxCloseFilter=()=>closeClipFilter(true);
function renderShelf(){
 if(!shelfItems)return;
 finishTemplateDrag();cards.clear();shelfDrag.retain([...shelfItems.clips,...shelfItems.downloads]);
 const visible=shelfView.filter(shelfItems.clips,clipboardFilter);
 render('clips',visible);render('downloads',shelfItems.downloads);syncSelection();
 if(!visible.length&&clipboardFilter!=='all')el('clips').firstChild.textContent='Нет файлов: '+shelfView.label(clipboardFilter)+'. Выберите другой формат.';
 const toggle=el('clip-filter-toggle');const formatLabel=shelfView.label(clipboardFilter);
 const caption=document.createElement('span');caption.textContent=formatLabel+' ⌄';toggle.replaceChildren(caption);
 toggle.title='Фильтр по формату · '+formatLabel;toggle.setAttribute('aria-label',toggle.title);
 toggle.classList.toggle('active',clipboardFilter!=='all');
 const menu=el('clip-filter-menu');menu.replaceChildren();
 for(const value of ['all',...shelfView.formats(shelfItems.clips)]){
  const button=document.createElement('button');button.textContent=shelfView.label(value);button.setAttribute('aria-pressed',String(value===clipboardFilter));
  button.onclick=()=>{if(busy)return;closeClipFilter(true);globalThis.attachBoxSaveClipboardFilter?.(value)};menu.append(button);
 }
}
globalThis.attachBoxApplyClipboardFilter=value=>{if(clipboardFilter!==value){clipboardFilter=value;renderShelf()}};
el('clip-filter-toggle').onclick=()=>{
 const open=el('clip-filter-menu').hidden;el('clip-filter-menu').hidden=!open;el('clip-filter-toggle').setAttribute('aria-expanded',String(open));
 if(open)el('clip-filter-menu').querySelector('button')?.focus({preventScroll:true});
};
document.addEventListener('pointerdown',event=>{if(!event.target.closest('.clip-filter'))closeClipFilter()});
document.addEventListener('focusin',event=>{if(!event.target.closest('.clip-filter'))closeClipFilter()});
async function load(){
 if(busy||globalThis.shelfDrag?.active)return;const seq=++version;
 try{
  const loading=setTimeout(()=>{if(seq===version&&!busy)status('Обновляю список файлов…')},220);
  const r=await request('list').finally(()=>clearTimeout(loading));if(seq!==version||busy)return;
  const available=new Map([...r.clips,...r.downloads].map(item=>[itemKey(item),item]));
  for(const key of selected.keys()){if(!available.has(key))selected.delete(key);else selected.set(key,available.get(key))}
  const unchanged=shelfItems&&JSON.stringify(r.clips)===JSON.stringify(shelfItems.clips)
   &&JSON.stringify(r.downloads)===JSON.stringify(shelfItems.downloads);
  shelfItems=r;globalThis.attachBoxApplyPrivacy?.(r.privacy);
  if(!unchanged)renderShelf();else if(selected.size)syncSelection();
  if(r.clipboardError)message(Error(r.clipboardError));else status(r.ready?'':'Хранилище недоступно');
 }catch(e){message(e)}
}
el('pick').onclick=async()=>{try{const items=await request('pick');if(items.length)await attachMany(items.map(item=>({item})))}catch(e){message(e)}};
el('send').onclick=()=>attachMany([...selected.values()].map(item=>({item})));
el('deselect').onclick=()=>{if(!busy){selected.clear();syncSelection()}};
el('refresh').onclick=load;
el('clear').onclick=async()=>{if(busy)return;try{await request('clear');await load()}catch(e){message(e)}};
el('close').onclick=()=>{if(!busy)request('close').catch(message)};
let escapeClosePending=false;
document.onkeydown=e=>{
 if(e.key==='Enter'&&!e.isComposing&&!e.repeat&&!e.ctrlKey&&!e.metaKey&&!e.altKey&&!e.shiftKey&&!busy&&!templateWorking){
  const editing=e.target.closest?.('input:not([type=checkbox]),textarea,[contenteditable]'),button=e.target.closest?.('button');
  if(button&&!button.matches('.item,#send'))return;
  if(!editing&&selected.size){e.preventDefault();attachMany([...selected.values()].map(item=>({item})));return}
 }
 if(e.key==='Escape'){
  e.preventDefault();e.stopImmediatePropagation();
  if(e.repeat||e.isComposing)return;
  escapeClosePending=false;
  if(globalThis.attachBoxCancelExportDrag?.())return;
  if(globalThis.attachBoxCloseHistoryMenu?.())return;
  if(globalThis.attachBoxCloseFilter?.())return;
  if(globalThis.attachBoxCancelSplitter?.())return;
  if(globalThis.attachBoxCloseSettings?.())return;
  if(finishTemplateDrag())return;
  if(!busy&&!templateWorking){
   if(!el('templates-workspace').hidden){showTemplates(false);el('templates-toggle').focus({preventScroll:true})}
   else escapeClosePending=true;
  }
 }
};
document.onkeyup=e=>{
 if(e.key!=='Escape')return;
 e.preventDefault();e.stopImmediatePropagation();
 if(escapeClosePending){escapeClosePending=false;if(!busy&&!templateWorking)request('close').catch(message)}
};

let templates=[],draft={id:null,name:'',shortcut:null,files:[]},dirty=false,templateWorking=false,lastDeleted=null;
const fileIdentity=file=>file.kind==='template'?'t:'+file.templateId+':'+file.index:'p:'+file.path;
function feedback(text,error=false){el('template-feedback').textContent=text;el('template-feedback').classList.toggle('error',error)}
function setTemplateWorking(value){
 templateWorking=value;for(const control of el('templates-workspace').querySelectorAll('button,input'))control.disabled=value;
 el('templates-toggle').disabled=value;el('close').disabled=value;
 el('template-save').textContent=value?'Сохраняем…':'Сохранить';
}
let drawerOffset=1,drawerFrame=0,drawerOpen=false;
function setDrawer(value,edge=value){
 drawerOffset=value;
 const ratio=(Number(document.documentElement.style.zoom)||1)*devicePixelRatio;
 const px=value===0||value===1?260*value:Math.round(260*value*ratio)/ratio;
 document.documentElement.style.setProperty('--drawer',px+'px');
 chrome.webview.postMessage({drawer:edge});
}
function showTemplates(show){
 if(busy||templateWorking)return;
 const editor=el('templates-workspace'),side=document.body.classList.contains('side-panel');
 cancelAnimationFrame(drawerFrame);
 drawerOpen=show;
 if(!show)finishTemplateDrag();
 if(show&&editor.hidden){
  editor.hidden=false;document.body.classList.add('workspace-visible');
  renderTemplateList();renderDraft();
 }
 el('templates-toggle').classList.toggle('active',show);
 request('layout',{expanded:show}).then(result=>globalThis.attachBoxApplyEffectiveScale?.(result?.scale)).catch(message);
 const start=drawerOffset,end=show?0:1;
 function finish(){
  setDrawer(end);document.body.classList.remove('sliding');
  if(!show){editor.hidden=true;document.body.classList.remove('workspace-visible')}
  else if(document.activeElement===el('templates-toggle'))el('template-name').focus({preventScroll:true});
  syncSelection();
 }
 if(side||matchMedia('(prefers-reduced-motion: reduce)').matches||start===end){finish();return}
 document.body.classList.add('sliding');
 const duration=(show?390:325)*Math.sqrt(Math.abs(end-start));
 let begin;
 function slide(time){
  begin??=time;
  const t=Math.min(1,(time-begin)/duration);
  if(t===1){finish();return}
  const k=t*t*(3-2*t);
  const u=Math.max(0,t-(show?5:12)/duration);
  setDrawer(start+(end-start)*k,start+(end-start)*u*u*(3-2*u));
  drawerFrame=requestAnimationFrame(slide);
 }
 drawerFrame=requestAnimationFrame(slide);
}
function updateDraftFromFields(){draft.name=el('template-name').value}
function selectTemplate(row){
 draft=row?{id:row.id,name:row.name,shortcut:row.shortcut,files:row.files.map(file=>({...file}))}:{id:null,name:'',shortcut:null,files:[]};dirty=false;renderDraft();renderTemplateList();
}
function renderDraft(){
 el('template-heading').textContent=draft.id?'Редактор шаблона':'Новый шаблон';
 el('template-file-count').textContent=draft.files.length;
 el('template-drop').classList.toggle('has-files',draft.files.length>0);
 el('template-name').value=draft.name;el('template-shortcut').value=draft.shortcut?.label||'';
 el('template-delete').hidden=!draft.id;el('template-apply').hidden=!draft.id;
 const list=el('template-files');list.replaceChildren();
 for(const [index,file] of draft.files.entries()){
  const chip=document.createElement('span');chip.className='template-file';
  const icon=document.createElement('span');icon.className='file-type';icon.textContent=file.contentKind==='text'||file.kind==='text'?'TXT':file.name.split('.').pop().slice(0,5).toUpperCase();
  const name=document.createElement('span');name.className='template-file-name';name.textContent=file.name;name.title=file.name;
  const remove=document.createElement('button');remove.innerHTML='<span class="close-glyph" aria-hidden="true"></span>';remove.setAttribute('aria-label','Убрать из шаблона '+file.name);remove.onclick=()=>{updateDraftFromFields();draft.files.splice(index,1);dirty=true;renderDraft()};
  chip.append(icon,name,remove);list.append(chip);
 }
 el('template-drop-hint').textContent=draft.files.length?'＋ Перетащите ещё файлы с полки':'Перетащите файлы с полки ниже';
 feedback(draft.files.length?draft.files.length+' файл(а) · '+size(draft.files.reduce((sum,file)=>sum+file.size,0)):'Копии файлов сохраняются на этом компьютере');
}
function renderTemplateList(){
 el('templates-count').textContent=templates.length;const list=el('template-list');list.replaceChildren();
 if(!templates.length){const empty=document.createElement('p');empty.className='template-empty';empty.textContent='Пока нет шаблонов. Соберите первый набор из файлов на полке.';list.append(empty)}
 for(const row of templates){
  const group=document.createElement('div');group.className='template-row'+(row.id===draft.id?' active':'');
  const select=document.createElement('button');select.className='template-select';select.title=row.name;
  const name=document.createElement('span');name.textContent=row.name;const meta=document.createElement('small');meta.textContent=row.shortcut?.label||row.files.length+' файл(а)';select.append(name,meta);
  select.onclick=()=>selectTemplate(row);
  const apply=document.createElement('button');apply.className='template-use';apply.textContent='↗';apply.title='Прикрепить '+row.name;apply.setAttribute('aria-label','Прикрепить шаблон '+row.name);apply.onclick=()=>useTemplate(row.id);
  group.append(select,apply);list.append(group);
 }
}
async function loadTemplates(){
 const next=await request('template-list');
 if(!globalThis.templatesRendered||JSON.stringify(next)!==JSON.stringify(templates)){
  templates=next;renderTemplateList();globalThis.templatesRendered=true;
 }
 return templates;
}
function addDraftFiles(files){
 if(busy||templateWorking)return;updateDraftFromFields();const exists=new Set(draft.files.map(fileIdentity));
 for(const item of files){if(!item?.name||(!item.path&&item.kind!=='template'))continue;const identity=fileIdentity(item);if(!exists.has(identity)){draft.files.push({...item,mime:item.mime||known[item.name.split('.').pop().toLowerCase()]||''});exists.add(identity)}}
 dirty=true;renderDraft();
}
async function saveDraft(){
 if(busy||templateWorking)return;updateDraftFromFields();setTemplateWorking(true);feedback('Сохраняем файлы…');
 try{
  const saved=await request('template-save',{id:draft.id,name:draft.name,shortcut:draft.shortcut,files:draft.files});
  await loadTemplates();selectTemplate(saved);feedback('Сохранено · доступно после перезапуска');
 }catch(e){feedback(e.message,true)}finally{setTemplateWorking(false)}
}
async function useTemplate(id){
 if(busy||templateWorking)return;const row=templates.find(row=>row.id===id);
 if(!row){message(Error('Шаблон не найден'));return}
 await attachMany(row.files.map(item=>({item})));
}
el('templates-toggle').onclick=()=>showTemplates(!drawerOpen);
el('templates-close').onclick=()=>showTemplates(false);
el('template-new').onclick=()=>selectTemplate(null);
el('template-name').oninput=()=>{draft.name=el('template-name').value;dirty=true};
el('shortcut-clear').onclick=()=>{draft.shortcut=null;dirty=true;el('template-shortcut').value=''};
el('template-shortcut').onkeydown=e=>{
 if(e.key==='Tab'||e.key==='Escape')return;
 e.preventDefault();e.stopPropagation();
 if(['Backspace','Delete','Escape'].includes(e.key)){draft.shortcut=null;el('template-shortcut').value='';dirty=true;return}
 if(['Meta','Alt','Shift','Control'].includes(e.key))return;
 if(!(e.ctrlKey||e.altKey||e.metaKey)||! /^(Key[A-Z]|Digit[0-9]|F([1-9]|1[0-2]))$/.test(e.code)){feedback('Используйте Win+, Alt+ или Control с буквой или цифрой. Например, Alt+Shift+1.',true);return}
 const label=(e.ctrlKey?'Ctrl+':'')+(e.altKey?'Alt+':'')+(e.shiftKey?'Shift+':'')+(e.metaKey?'Win+':'')+e.code.replace(/^(Key|Digit)/,'');
 draft.shortcut={ctrl:e.ctrlKey,alt:e.altKey,shift:e.shiftKey,meta:e.metaKey,code:e.code,label};el('template-shortcut').value=label;dirty=true;feedback('После сохранения сочетание будет доступно в Windows');
};
el('template-drop').ondragover=e=>{if([...e.dataTransfer.types].includes('application/x-attachbox-files')){e.preventDefault();e.dataTransfer.dropEffect='copy';el('template-drop').classList.add('drag-over')}};
el('template-drop').ondragleave=e=>{if(!el('template-drop').contains(e.relatedTarget))el('template-drop').classList.remove('drag-over')};
el('template-drop').ondrop=e=>{e.preventDefault();el('template-drop').classList.remove('drag-over');try{const files=JSON.parse(e.dataTransfer.getData('application/x-attachbox-files'));if(Array.isArray(files))addDraftFiles(files)}catch{feedback('Перетаскивайте карточки файлов с полки.',true)}};
el('template-add-selected').onclick=()=>{if(!selected.size){feedback('Сначала отметьте файлы галочками на полке.',true);return}addDraftFiles([...selected.values()])};
el('template-save').onclick=saveDraft;
el('template-apply').onclick=()=>{if(dirty){feedback('Сначала сохраните изменения шаблона.',true);return}useTemplate(draft.id)};
el('template-delete').onclick=async()=>{
 if(!draft.id||templateWorking)return;setTemplateWorking(true);
 try{lastDeleted=draft.id;templates=await request('template-delete',{id:draft.id});selectTemplate(null);el('template-undo').hidden=false;status('Шаблон удалён')}catch(e){feedback(e.message,true)}finally{setTemplateWorking(false)}
};
el('template-undo').onclick=async()=>{if(!lastDeleted||busy||templateWorking)return;try{templates=await request('template-restore',{id:lastDeleted});renderTemplateList();selectTemplate(templates.find(row=>row.id===lastDeleted));el('template-undo').hidden=true;lastDeleted=null;showTemplates(true);status('Шаблон восстановлен')}catch(e){message(e)}};
chrome.storage?.onChanged?.addListener((changes,area)=>{if(area==='local'&&(changes.clips||changes.clipboardError||changes.privacy)&&!busy)load()});
setInterval(()=>{if(globalThis.panelVisible!==false&&!document.hidden)load()},60000);
async function initializePanel(){
 try{
  const initialError=new URLSearchParams(location.hash.slice(1).split('&').slice(1).join('&')).get('error');
  if(silentTemplate&&initialError){message(Error(initialError));return}
  if(autoTemplate&&!initialError){
   status('Открываем сохранённый шаблон…');
   const row=await request('template-get',{id:autoTemplate});
   templates=[row];selectTemplate(row);
   await useTemplate(row.id);
   return;
  }
  await load();await loadTemplates();if(initialError)message(Error(initialError));
 }catch(e){message(e)}
}
initializePanel();


