(()=>{
 const held=new Set(),releaseWaiters=new Set();globalThis.attachBoxPressedKeys=held;
 const release=()=>{if(!held.size)for(const finish of [...releaseWaiters])finish()};
 globalThis.attachBoxWaitForKeys=()=>!held.size?Promise.resolve():new Promise((resolve,reject)=>{
  const finish=()=>{clearTimeout(timer);releaseWaiters.delete(finish);resolve()};
  const timer=setTimeout(()=>{releaseWaiters.delete(finish);reject(Error('Отпустите зажатые клавиши и повторите действие.'))},4000);
  releaseWaiters.add(finish);
 });
 const editable=node=>node?.closest?.('input:not([type=checkbox]):not([type=radio]),textarea,[contenteditable]');
 const focusables=()=>[...document.querySelectorAll('button:not(:disabled),input:not(:disabled),textarea:not(:disabled),select:not(:disabled),a[href],[tabindex]:not([tabindex="-1"])')].filter(node=>node.getClientRects().length&&!node.hidden&&!node.closest('[inert]'));
 window.addEventListener('keydown',event=>{
  held.add(event.code||event.key);
  const key=event.key.toLowerCase(),command=event.ctrlKey||event.metaKey;
  // Cancel browser defaults when the browser actually delivers the shortcut.
  // OS-reserved combinations are outside a document's control.
  if(command&&['w','t','n','r','l','p','f','j','h','d','o','q','[',']','tab'].includes(key)||['F5','F11'].includes(event.key)||event.altKey&&['ArrowLeft','ArrowRight'].includes(event.key)&&!editable(event.target)||event.key==='Backspace'&&!editable(event.target))event.preventDefault();
  if(event.key==='Tab'&&!command&&!event.altKey){
   const nodes=focusables(),first=nodes[0],last=nodes[nodes.length-1],active=document.activeElement;
   if(first&&(!nodes.includes(active)||!event.shiftKey&&active===last||event.shiftKey&&active===first)){
    event.preventDefault();(event.shiftKey?last:first).focus({preventScroll:true});
   }
  }
 },true);
 window.addEventListener('keyup',event=>{held.delete(event.code||event.key);release()},true);
 window.addEventListener('blur',()=>{held.clear();release()});
 for(const name of ['keydown','keypress','keyup'])document.addEventListener(name,event=>event.stopPropagation());
})();
