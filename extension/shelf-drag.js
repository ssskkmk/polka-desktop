function createShelfDrag(api){
 let active=false;
 return {get active(){return active},retain(){},watch(button,card,item){
  let start,block=false;
  button.addEventListener('pointerdown',e=>{
   block=false;start=e.button===0&&api.canDrag()&&!api.busy()?[e.clientX,e.clientY]:null;
  });
  button.addEventListener('click',e=>{if(block){e.stopImmediatePropagation();block=false}},true);
  button.addEventListener('pointermove',async e=>{
   if(!start||active||!(e.buttons&1)||Math.hypot(e.clientX-start[0],e.clientY-start[1])<6)return;
   start=null;block=true;active=true;
   const items=api.selected().has(api.key(item))?[...api.selected().values()]:[item];
   try{await api.request('drag',{items})}catch(err){api.error(err)}finally{active=false}
  });
 }};
}
