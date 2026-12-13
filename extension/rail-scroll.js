(()=>{
 // A vertical mouse wheel navigates horizontal file shelves on Windows.
 for(const id of ['clips','downloads']){
  const rail=document.getElementById(id);
  rail.addEventListener('wheel',event=>{
   if(document.body.classList.contains('side-panel'))return;
   if(event.ctrlKey||event.metaKey||event.altKey||!event.deltaY||Math.abs(event.deltaX)>Math.abs(event.deltaY))return;
   const max=rail.scrollWidth-rail.clientWidth;if(max<=1)return;
   const unit=event.deltaMode===1?16:event.deltaMode===2?rail.clientWidth:1;
   rail.scrollLeft=Math.max(0,Math.min(max,rail.scrollLeft+event.deltaY*unit));
   event.preventDefault();
  },{passive:false});
 }
})();
