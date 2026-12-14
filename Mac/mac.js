(() => {
  const handlers = [];
  window.chrome = {webview:{
    postMessage: value => window.webkit.messageHandlers.polka.postMessage(JSON.parse(JSON.stringify(value))),
    addEventListener: (_,fn) => handlers.push(fn)
  }};
  window.polkaReceive = data => handlers.forEach(fn=>fn({data}));
})();
