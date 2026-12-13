(()=>{
 let policy={retentionMs:86400000},revision=0,saving=false;
 const toggle=el('history-retention-toggle'),menu=el('history-retention-menu'),options=[...menu.querySelectorAll('[data-retention]')],labels={900000:'15 минут',3600000:'1 час',21600000:'6 часов',86400000:'24 часа'};
 function apply(value){
  if(!value)return;policy={...policy,...value};el('history-retention').value=String(policy.retentionMs);el('history-retention-label').textContent=labels[policy.retentionMs]||'24 часа';toggle.setAttribute('aria-label','Срок хранения истории: '+(labels[policy.retentionMs]||'24 часа'));
  for(const button of options)button.setAttribute('aria-selected',String(Number(button.dataset.retention)===policy.retentionMs));
  const period=document.querySelector('.period');if(period)period.textContent=labels[policy.retentionMs]||'24 часа';
 }
 async function save(){
  if(saving||busy)return;saving=true;revision++;toggle.disabled=true;
  try{apply(await request('privacy-save',{patch:{retentionMs:Number(el('history-retention').value)}}));await load();status('Срок хранения сохранён')}
  catch(error){apply(policy);message(error)}finally{saving=false;toggle.disabled=busy}
 }
 function close(focus=false){if(menu.hidden)return false;menu.hidden=true;toggle.setAttribute('aria-expanded','false');if(focus)toggle.focus({preventScroll:true});return true}
 function position(){
  const rect=toggle.getBoundingClientRect(),zoom=Number(document.documentElement.style.zoom)||1,height=menu.getBoundingClientRect().height;
  menu.style.width=rect.width/zoom+'px';menu.style.left=Math.max(8,Math.min(innerWidth-rect.width-8,rect.left))/zoom+'px';
  const above=rect.bottom+height+6>innerHeight-8;menu.dataset.direction=above?'up':'down';menu.style.top=Math.max(8,above?rect.top-height-6:rect.bottom+6)/zoom+'px';
 }
 function open(){
  if(saving||busy)return;menu.hidden=false;toggle.setAttribute('aria-expanded','true');position();
  (options.find(button=>Number(button.dataset.retention)===policy.retentionMs)||options[0]).focus({preventScroll:true});
 }
 toggle.onclick=()=>menu.hidden?open():close(true);
 for(const button of options)button.onclick=()=>{if(saving||busy)return;close(true);el('history-retention').value=button.dataset.retention;save()};
 const navigate=event=>{
  if(!['ArrowDown','ArrowUp','Home','End'].includes(event.key))return;event.preventDefault();event.stopPropagation();
  if(menu.hidden){open();return}
  const current=options.indexOf(document.activeElement),next=event.key==='Home'?0:event.key==='End'?options.length-1:(current+(event.key==='ArrowDown'?1:-1)+options.length)%options.length;options[next].focus({preventScroll:true});
 };
 toggle.onkeydown=navigate;menu.onkeydown=navigate;
 document.addEventListener('pointerdown',event=>{if(!event.target.closest('.history-field')&&!menu.contains(event.target))close()});
 document.addEventListener('focusin',event=>{if(!event.target.closest('.history-field')&&!menu.contains(event.target))close()});
 document.querySelector('.settings-content').addEventListener('scroll',()=>{if(menu.hidden)return;const rect=toggle.getBoundingClientRect(),area=document.querySelector('.settings-content').getBoundingClientRect();if(rect.bottom<area.top||rect.top>area.bottom)close();else position()},{passive:true});window.addEventListener('resize',()=>close());
 globalThis.attachBoxCloseHistoryMenu=()=>close(true);globalThis.attachBoxApplyPrivacy=apply;

 chrome.storage.onChanged.addListener((changes,area)=>{if(area==='local'&&changes.privacy){revision++;apply(changes.privacy.newValue)}});
 const initial=revision;request('privacy-get').then(value=>{if(initial===revision)apply(value)}).catch(message);
})();
