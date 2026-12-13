(()=>{
 function format(item){
  if(item.kind==='text')return 'ext:txt';
  const name=String(item.name||'').split(/[\\/]/).pop(),dot=name.lastIndexOf('.');
  const ext=dot>0?name.slice(dot+1).toLowerCase():'';
  return /^[a-z0-9][a-z0-9_+-]{0,31}$/.test(ext)?'ext:'+ext:'noext';
 }
 const label=value=>value==='all'?'Все форматы':value==='noext'?'Без расширения':value.slice(4).toUpperCase();
 const formats=items=>[...new Set(items.map(format))].sort((a,b)=>label(a).localeCompare(label(b),'ru'));
 const filter=(items,value)=>value==='all'?items:items.filter(item=>format(item)===value);
 globalThis.shelfView={format,label,formats,filter};
})();
