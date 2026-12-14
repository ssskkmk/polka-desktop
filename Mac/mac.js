(() => {
  const handlers = [];
  window.chrome = {webview:{
    postMessage: value => window.webkit.messageHandlers.polka.postMessage(JSON.parse(JSON.stringify(value))),
    addEventListener: (_,fn) => handlers.push(fn)
  }};
  window.polkaReceive = data => handlers.forEach(fn=>fn({data}));
})();

window.polkaAccess = state => {
  let help = document.getElementById('paste-help');
  if (state.pasteBlocked && !help) {
    help = document.createElement('button');
    help.id = 'paste-help';
    help.textContent = 'Проверить доступ';
    help.onclick = () => request('paste-info').catch(message);
    document.getElementById('status').after(help);
  } else if (!state.pasteBlocked) help?.remove();
  const rail = document.getElementById('downloads');
  if (state.folderDenied) {
    const button = document.createElement('button');
    button.textContent = 'Разрешить доступ к «Загрузкам»';
    button.title = 'В разделе «Файлы и папки» включите папку загрузок для Polka';
    button.onclick = () => request('folder-settings').catch(message);
    rail.replaceChildren(button);
  } else if (state.folderOff) {
    rail.textContent = 'Загрузки отключены в меню Полки';
  }
  if (state.historyOff && !state.clips.length) {
    document.getElementById('clips').textContent = 'История отключена в меню Полки';
  }
};
