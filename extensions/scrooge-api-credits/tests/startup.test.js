import test from 'node:test';
import assert from 'node:assert/strict';
let sequence=0;
async function worker({storageFails=false,alarmFails=false,connectFails=false,cleanupWait=null}={}) {
  const events={};let connections=0;
  const event=name=>({addListener:callback=>{events[name]=callback;}});
  const api={runtime:{id:'test',getURL:path=>'chrome-extension://test/'+path,
    onMessage:event('message'),onStartup:event('startup'),onInstalled:event('installed'),
    connectNative:()=>{connections++;if(connectFails)throw Error('Native startup failed');
      return {onMessage:event('native'),onDisconnect:event('disconnect'),postMessage:()=>{}};}},
    tabs:{onRemoved:event('removed'),get:async()=>null},
    alarms:{onAlarm:event('alarm'),create:async()=>{if(alarmFails)throw Error('Alarm unavailable');}},
    storage:{session:{get:async()=>{if(cleanupWait)await cleanupWait;if(storageFails)throw Error('Storage unavailable');return {};},set:async()=>{}}}};
  globalThis.chrome=api;
  const module=await import('../worker.js?startup='+sequence++);
  return {events,initialized:module.initialized,connections:()=>connections,allowConnect:()=>{connectFails=false;}};
}
test('startup still connects when alarm and session cleanup fail',async()=>{
  const w=await worker({storageFails:true,alarmFails:true});await w.initialized;
  assert.equal(w.connections(),1);assert.equal(typeof w.events.message,'function');
});
test('synchronous native failure does not kill listener; alarm retries',async()=>{
  const w=await worker({connectFails:true});await w.initialized;
  let result;w.events.message({type:'status'},{id:'test',url:'chrome-extension://test/popup.html'},r=>result=r);
  assert.match(result.status,/Check the Chrome Bridge/);
  w.allowConnect();w.events.alarm({name:'reconnect'});assert.equal(w.connections(),3);
  w.events.alarm({name:'unrelated'});assert.equal(w.connections(),3);
  w.events.disconnect();w.events.alarm({name:'reconnect'});assert.equal(w.connections(),4);
});
test('startup events cannot connect until old-tab cleanup completes',async()=>{
  let release;const cleanupWait=new Promise(resolve=>release=resolve);
  const w=await worker({cleanupWait});w.events.installed();w.events.startup();assert.equal(w.connections(),0);
  release();await w.initialized;assert.equal(w.connections(),1);
});
