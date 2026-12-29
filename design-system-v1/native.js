window.AmadeusGlass=Object.freeze({version:1,mount});
function boot() {
  // This path is separate from the wallpaper and its legacy preview bridge.
  if(window!==window.top||!window.chrome?.webview)return;
  const address=location.href;
  const match=/^https:\/\/amadeus\.invalid\/glass\.html\?surface=(panel|dock)&session=([0-9a-f]{32})$/.exec(address);
  const element=document.getElementById('glass');
  if(!match||!element)return;
  const [,surface,session]=match, bridge=window.chrome.webview;
  const type='glass.v1';
  let revision=0,seq=0,alive=true;
  function post(intent) {
    if(!alive||location.href!==address)return;
    bridge.postMessage(JSON.stringify({type,surface,session,revision,seq:++seq,...intent}));
  }
  const view=mount(element,{surface,onIntent:post,material:'local'});
  function receive({data}) {
    if(!alive||location.href!==address||data?.type!==type||data.surface!==surface||
        data.session!==session||!Number.isSafeInteger(data.revision)||data.revision<=revision||
        !data.state||typeof data.state!=='object'||Array.isArray(data.state))return;
    revision=data.revision;
    if('texture' in data)view.setTexture(data.texture);
    view.render(data.state,{activate:data.activate===true,transcript:data.transcript});
  }
  bridge.addEventListener('message',receive);
  addEventListener('pagehide',()=>{
    alive=false;bridge.removeEventListener('message',receive);view.unmount();
  },{once:true});
  post({op:'ready'});
}
if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',boot,{once:true});
else boot();
