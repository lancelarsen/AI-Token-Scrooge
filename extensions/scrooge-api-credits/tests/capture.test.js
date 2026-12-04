import test from 'node:test';
import assert from 'node:assert/strict';
import vm from 'node:vm';
import fs from 'node:fs/promises';
const source=await fs.readFile(new URL('../capture.js',import.meta.url),'utf8');
const login='https://api.openai.com/v1/dashboard/onboarding/login', grants='https://api.openai.com/v1/dashboard/billing/credit_grants';
function harness(responses, now=Date.now()){
  const events=[];
  class XHR {open(){}setRequestHeader(){}send(){}}
  const window={addEventListener(){},postMessage:e=>events.push(e),fetch:async url=>new Response(JSON.stringify(responses[url]),{status:200})};
  const context={window,XMLHttpRequest:XHR,location:{href:'https://platform.openai.com/',origin:'https://platform.openai.com'},URL,Headers,TextDecoder,Uint8Array,Date:class extends Date {static now(){return now;}}};
  vm.runInNewContext(source,context);
  return {window,events};
}
const data={total_granted:50,total_used:12.5,total_available:37.5,grants:{data:[{id:'grant-fixture',grant_amount:50,used_amount:12.5,
  effective_at:1,expires_at:null,is_scheduled:false,is_held_for_prepaid_transition:false}]}};
const identity={user:{id:'user-fixture',session:'synthetic-secret',orgs:{data:[{id:'org-fixture'}]}},secret:'synthetic-secret'};
async function settle(h){for(let i=0;i<50 && !h.events.some(e=>e.reading || e.error);i++)await new Promise(r=>setTimeout(r,5));}
test('observes page responses and exports only normalized fields',async()=>{
  const h=harness({[login]:identity,[grants]:data});
  await h.window.fetch(login,{method:'POST'});
  await h.window.fetch(grants,{headers:{'OpenAI-Organization':'org-fixture',Authorization:'synthetic-secret'}});
  await settle(h);
  const result=h.events.find(e=>e.reading)?.reading;
  assert.equal(result?.available,37.5);assert.equal(result.subject,'user-fixture');
  assert.equal(JSON.stringify(h.events).includes('synthetic-secret'),false);
});
test('does not accept a grant belonging to an unverified organization',async()=>{
  const h=harness({[login]:identity,[grants]:data});
  await h.window.fetch(login,{method:'POST'});
  await h.window.fetch(grants,{headers:{'OpenAI-Organization':'org-other'}});
  await settle(h);assert.equal(h.events.some(e=>e.reading),false);assert.equal(h.events.at(-1).error,'auth');
});

const grant=(id,amount,used,effective,expiry,extra={})=>({id,grant_amount:amount,used_amount:used,
  effective_at:effective,expires_at:expiry,is_scheduled:false,is_held_for_prepaid_transition:false,...extra});
async function readAt(rows,now,available) {
  const total_granted=rows.reduce((sum,g)=>sum+g.grant_amount,0);
  const h=harness({[login]:identity,[grants]:{total_granted,total_used:total_granted-available,total_available:available,grants:{data:rows}}},now*1000);
  await h.window.fetch(login,{method:'POST'});
  await h.window.fetch(grants,{headers:{'OpenAI-Organization':'org-fixture'}});
  await settle(h);return h.events.at(-1);
}
test('current monthly grant excludes the previous expired allowance',async()=>{
  const result=await readAt([grant('old',116,116,1,100),grant('new',200,.05,100,200)],150,199.95);
  assert.equal(result.reading.granted,200);assert.equal(result.reading.used,.05);
  assert.equal(result.reading.available,199.95);assert.equal(result.reading.grants.length,1);
});
test('monthly boundary replaces even a same-sized grant without carrying previous usage',async()=>{
  const rows=[grant('old',200,190,1,100),grant('new',200,0,100,200)];
  const before=(await readAt(rows,99,10)).reading;
  const after=(await readAt(rows,100,200)).reading;
  assert.equal(before.granted,200);assert.equal(before.used,190);
  assert.equal(after.granted,200);assert.equal(after.used,0);assert.equal(after.grants[0].id,'new');
});
test('spent current grants stay in denominator; scheduled held and future grants do not',async()=>{
  const rows=[grant('spent',50,50,1,200),grant('active',200,.05,1,200),
    grant('scheduled',100,0,1,200,{is_scheduled:true}),
    grant('held',100,0,1,200,{is_held_for_prepaid_transition:true}),grant('future',100,0,151,200)];
  const r=(await readAt(rows,150,199.95)).reading;
  assert.equal(r.granted,250);assert.equal(r.used,50.05);assert.equal(r.grants.length,1);
});
test('expiration without renewal is an empty pool, not a fabricated monthly allowance',async()=>{
  const r=(await readAt([grant('old',200,10,1,100)],100,0)).reading;
  assert.equal(r.granted,0);assert.equal(r.used,0);assert.equal(r.available,0);
});
test('inconsistent current balance fails instead of creating misleading capacity',async()=>{
  assert.equal((await readAt([grant('active',200,.05,1,200)],150,100)).error,'unsupported');
});

test('Platform inactive consumed grant with null expiry does not inflate current allowance',async()=>{
  const r=(await readAt([grant('inactive',116,116,1,null),grant('current',200,.04650212,100,200)],150,199.95349788)).reading;
  assert.equal(r.granted,200);assert.equal(r.used,.04650212);assert.equal(r.available,199.95349788);
});
test('null expiry alone is not inactive: retain remaining credit and overage',async()=>{
  const r=(await readAt([grant('purchased',50,10,1,null)],150,40)).reading;
  assert.equal(r.granted,50);assert.equal(r.used,10);
  const debt=(await readAt([grant('overage',50,52,1,null)],150,-2)).reading;
  assert.equal(debt.used,52);assert.equal(debt.available,-2);
  const empty=(await readAt([grant('inactive',50,50,1,null)],150,0)).reading;
  assert.equal(empty.granted,0);assert.equal(empty.used,0);
});
