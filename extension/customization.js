(()=>{
 const defaults={design:'glass',placement:'center',clipboardFilter:'all',scale:1,theme:'dark',accent:'#3574f0',shortcut:{ctrl:false,alt:true,shift:false,meta:false,code:'KeyV',label:'Alt+V'}};
 const palette=[['#3574f0','Синий'],['#7e6bf1','Фиолетовый'],['#c760a4','Розовый'],['#d78735','Оранжевый'],['#4a976c','Зелёный'],['#249ba7','Бирюзовый']];
 const themes={dark:{bg:'#1e1f22',panel:'#2b2d30',tool:'#25262a',line:'#393b40',text:'#dfe1e5',muted:'#9da0a8',dim:'#777c85',hover:'#35373c',card:'#292b30',thumb:'#33363d',field:'#23252a',border:'#4e5157'},gray:{bg:'#303236',panel:'#3b3d42',tool:'#35373c',line:'#53565e',text:'#f0f1f3',muted:'#bec1c8',dim:'#a0a5ae',hover:'#484b52',card:'#3a3d43',thumb:'#464a52',field:'#32353b',border:'#646974'},light:{bg:'#f7f8fa',panel:'#ffffff',tool:'#f0f1f4',line:'#d9dce3',text:'#252830',muted:'#606773',dim:'#727b89',hover:'#e9ecf2',card:'#ffffff',thumb:'#edf0f5',field:'#f4f6f9',border:'#bbc1cc'}};
 const headerObserver=new ResizeObserver(()=>document.documentElement.style.setProperty('--shelf-header-height',document.querySelector('header').offsetHeight+'px'));headerObserver.observe(document.querySelector('header'));
 let settings={...defaults},revision=0,queue=Promise.resolve(),closing;
 const label=s=>(s.ctrl?'Ctrl+':'')+(s.alt?'Alt+':'')+(s.shift?'Shift+':'')+(s.meta?'Win+':'')+s.code.replace(/^(Key|Digit)/,'');
 const feedback=(text,error=false)=>{el('settings-feedback').textContent=text;el('settings-feedback').classList.toggle('error',error)};
 let renderedScale;
 globalThis.attachBoxApplyEffectiveScale=scale=>{if(typeof scale==='number'&&Number.isFinite(scale))document.documentElement.style.zoom=String(scale)};
 window.addEventListener('message',event=>{if(event.source===parent&&event.data?.type==='attachbox-layout-scale'&&event.data.token===token)attachBoxApplyEffectiveScale(event.data.scale)});
 const initialScale=Number(new URLSearchParams(location.hash.split('&').slice(1).join('&')).get('scale'));if(initialScale>=.7&&initialScale<=1.3)attachBoxApplyEffectiveScale(initialScale);
 function apply(value,resize=true){
  const scale=typeof value?.scale==='number'&&Number.isFinite(value.scale)?Math.max(.7,Math.min(1.3,value.scale)):1;
  settings={design:value?.design==='ide'?'ide':defaults.design,placement:['left','right'].includes(value?.placement)?value.placement:'center',clipboardFilter:value?.clipboardFilter||'all',scale,theme:themes[value?.theme]?value.theme:'dark',accent:palette.some(([color])=>color===value?.accent)?value.accent:defaults.accent,shortcut:value?.shortcut||defaults.shortcut};
  if(!scaleGesture){el('panel-scale').value=String(Math.round(scale*100));el('panel-scale-value').value=Math.round(scale*100)+'%'}
  document.body.classList.toggle('side-panel',settings.placement!=='center');document.body.dataset.placement=settings.placement;
  for(const button of document.querySelectorAll('[data-placement]'))button.setAttribute('aria-pressed',String(button.dataset.placement===settings.placement));
  globalThis.attachBoxApplyClipboardFilter?.(settings.clipboardFilter);
  const layoutKey=[scale,settings.placement,settings.design,settings.theme,settings.accent].join(':');
  if(resize&&renderedScale!==layoutKey){renderedScale=layoutKey;request('layout',{scale,placement:settings.placement,design:settings.design,theme:settings.theme,accent:settings.accent}).then(result=>attachBoxApplyEffectiveScale(result?.scale)).catch(error=>feedback(error.message,true))}
  const root=document.documentElement;root.dataset.theme=settings.theme;root.dataset.design=settings.design;
  for(const button of document.querySelectorAll('button[data-design]'))button.setAttribute('aria-pressed',String(button.dataset.design===settings.design));
  for(const [key,color] of Object.entries(themes[settings.theme]))root.style.setProperty('--'+key,color);
  root.style.setProperty('--blue',settings.accent);root.style.setProperty('--selected',`color-mix(in srgb, ${settings.accent} 24%, var(--panel))`);
  root.style.colorScheme=settings.theme==='light'?'light':'dark';
  el('opening-shortcut').value=label(settings.shortcut);
  document.querySelector('.shortcut').textContent=label(settings.shortcut);
  document.querySelector('.aside-hint').textContent='Проводник · Ctrl+C';
  const hint=document.createElement('span');hint.textContent='Полка · '+label(settings.shortcut);document.querySelector('.aside-hint').append(document.createElement('br'),hint);
  for(const button of document.querySelectorAll('[data-theme]'))button.setAttribute('aria-pressed',String(button.dataset.theme===settings.theme));
  for(const button of el('accent-options').children)button.setAttribute('aria-pressed',String(button.dataset.accent===settings.accent));
 }
 globalThis.attachBoxSaveClipboardFilter=clipboardFilter=>save({clipboardFilter});
 function save(patch){
  const next={...settings,...patch};apply(next);feedback('Сохранение…');revision++;
  queue=queue.catch(()=>{}).then(async()=>{
   try{await request('settings-save',{settings:next,patch});feedback('Сохранено')}
   catch(error){feedback(error.message,true);const saved=await request('settings-get').catch(()=>defaults);apply(saved)}
  });
 }
 const startup=el('start-with-windows'),startupError=el('startup-error');
 let savingStartup=false;
 async function syncStartup(write=false){
  if(savingStartup)return;
  savingStartup=true;startup.disabled=true;startupError.hidden=true;
  const previous=write?!startup.checked:startup.checked;
  try{
   startup.checked=await request(write?'startup-set':'startup-get',{enabled:startup.checked});
   startup.disabled=false;
  }catch{
   startup.checked=previous;startup.disabled=!write;
   startupError.textContent='Не удалось '+(write?'изменить':'проверить')+' автозапуск. Проверьте права доступа Windows.';
   startupError.hidden=false;
  }finally{savingStartup=false}
 }
 startup.addEventListener('change',()=>syncStartup(true));
 function show(open){
  if(open)syncStartup();
  const panel=el('settings-panel');clearTimeout(closing);if(!open){cancelScale();globalThis.attachBoxCloseHistoryMenu?.()}
  el('settings-toggle').setAttribute('aria-expanded',String(open));
  for(const node of document.querySelectorAll('header > :not(#settings-toggle),main,footer,#templates-workspace'))node.inert=open;
  if(open){panel.hidden=false;el('settings-scrim').hidden=false;panel.classList.remove('closing');el('settings-scrim').classList.remove('closing');el('settings-close').focus({preventScroll:true})}
  else{panel.classList.add('closing');el('settings-scrim').classList.add('closing');closing=setTimeout(()=>{panel.hidden=true;el('settings-scrim').hidden=true},235);el('settings-toggle').focus({preventScroll:true})}
 }
 globalThis.attachBoxCloseSettings=()=>{if(el('settings-panel').hidden||el('settings-panel').classList.contains('closing'))return false;show(false);return true};
 el('settings-toggle').onclick=()=>show(el('settings-toggle').getAttribute('aria-expanded')!=='true');el('settings-close').onclick=()=>show(false);el('settings-scrim').onclick=()=>show(false);
 for(const button of document.querySelectorAll('button[data-design]'))button.onclick=()=>save({design:button.dataset.design});
 for(const button of document.querySelectorAll('[data-placement]'))button.onclick=()=>save({placement:button.dataset.placement});
 for(const button of document.querySelectorAll('[data-theme]'))button.onclick=()=>save({theme:button.dataset.theme});
 for(const [color,name] of palette){const button=document.createElement('button');button.dataset.accent=color;button.style.setProperty('--swatch',color);button.title=name;button.setAttribute('aria-label',name);button.onclick=()=>save({accent:color});el('accent-options').append(button)}
 // Scale gesture: preview the percentage; commit only after release.
 const scaleInput=el('panel-scale'),scaleOutput=el('panel-scale-value');let scaleGesture=false;
 function commitScale(){scaleGesture=false;const scale=Number(scaleInput.value)/100;if(scale!==settings.scale)save({scale})}
 function cancelScale(){scaleGesture=false;scaleInput.value=String(Math.round(settings.scale*100));scaleOutput.value=Math.round(settings.scale*100)+'%'}
 scaleInput.onpointerdown=()=>{scaleGesture=true;revision++};
 scaleInput.oninput=()=>{revision++;scaleOutput.value=scaleInput.value+'%'};
 scaleInput.onchange=()=>{if(!scaleGesture)commitScale()};
 scaleInput.onpointerup=commitScale;scaleInput.onpointercancel=cancelScale;
 scaleInput.onkeydown=event=>{if(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown','Home','End','PageUp','PageDown'].includes(event.key))scaleGesture=true};
 scaleInput.onkeyup=event=>{if(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown','Home','End','PageUp','PageDown'].includes(event.key))commitScale()};
 window.addEventListener('blur',cancelScale);
 // End scale gesture.
 el('opening-reset').onclick=()=>save({shortcut:defaults.shortcut});
 el('opening-shortcut').onkeydown=event=>{
  if(['Tab','Escape'].includes(event.key))return;
  event.preventDefault();event.stopPropagation();
  if(event.repeat||event.isComposing||['Control','Meta','Alt','Shift'].includes(event.key))return;
  if(!(event.ctrlKey||event.altKey||event.metaKey)||!/^(Key[A-Z]|Digit[0-9]|F([1-9]|1[0-2]))$/.test(event.code)){feedback('Используйте Ctrl+, Alt+ или Win+ с буквой или цифрой',true);return}
  const shortcut={ctrl:event.ctrlKey,alt:event.altKey,shift:event.shiftKey,meta:event.metaKey,code:event.code};shortcut.label=label(shortcut);save({shortcut});
 };
 chrome.storage.onChanged.addListener((changes,area)=>{if(area==='local'&&changes.appearance){revision++;apply(changes.appearance.newValue)}});
 const initialPlacement=new URLSearchParams(location.hash.split('&').slice(1).join('&')).get('placement');
 const initialParams=new URLSearchParams(location.hash.split('&').slice(1).join('&'));
 apply({...defaults,placement:initialPlacement,design:initialParams.get('design'),theme:initialParams.get('theme'),accent:initialParams.get('accent')},false);const initial=revision;request('settings-get').then(value=>{if(initial===revision)apply(value)}).catch(error=>feedback(error.message,true)).finally(async()=>{await Promise.resolve(document.fonts?.ready).catch(()=>{});parent.postMessage({type:'attachbox-panel-ready',token},'*')});
})();
