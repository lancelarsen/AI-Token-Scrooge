import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import vm from 'node:vm';
const source = await readFile(new URL('../popup.js',import.meta.url),'utf8');
const tick = () => new Promise(resolve=>setImmediate(resolve));
function popup(sendMessage) {
  const element = () => ({textContent:'',children:[],append(child){this.children.push(child);},replaceChildren(){this.children=[];}});
  const status=element(),accounts=element(),timers=[];
  let retry;
  vm.runInNewContext(source,{
    document:{querySelector:selector=>selector==='#status'?status:accounts,createElement:element},
    chrome:{runtime:{sendMessage}},Intl,
    setInterval:fn=>{retry=fn;},setTimeout:fn=>{timers.push(fn);return timers.length;},clearTimeout:()=>{}
  });
  return {status,accounts,timers,retry:()=>retry()};
}
test('popup retries after missing receiver and clears stale failure on recovery',async()=>{
  let available=false;
  const p=popup(async()=>{if(!available)throw Error('Receiving end does not exist');return {status:'Connected to Scrooge',jobs:[]};});
  await tick();assert.equal(p.status.textContent,'Background Connection Unavailable');
  assert.match(p.accounts.children[0].textContent,/reload Scrooge API Credits/);
  available=true;p.retry();await tick();
  assert.equal(p.status.textContent,'Connected to Scrooge');assert.equal(p.accounts.children.length,0);
});
test('popup times out a hung worker and retries without overlapping requests',async()=>{
  let calls=0;
  const p=popup(()=>{calls++;return calls===1?new Promise(()=>{}):Promise.resolve({status:'Recovered',jobs:[]});});
  p.retry();assert.equal(calls,1);p.timers[0]();await tick();
  assert.equal(p.status.textContent,'Background Connection Unavailable');
  p.retry();await tick();assert.equal(p.status.textContent,'Recovered');
});
test('popup treats an absent response as unavailable',async()=>{
  const p=popup(async()=>undefined);await tick();assert.equal(p.status.textContent,'Background Connection Unavailable');
});
