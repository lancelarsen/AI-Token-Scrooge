const status = document.querySelector('#status'), accounts = document.querySelector('#accounts');
let signature = '';
let refreshing = false;
function unavailable() {
  status.textContent = 'Background Connection Unavailable';
  signature = '';
  accounts.replaceChildren();
  const help = document.createElement('p');
  help.className = 'note';
  help.textContent = 'Retrying automatically. If this continues, reload Scrooge API Credits on chrome://extensions, then reopen this popup. Open Errors there if reloading does not help.';
  accounts.append(help);
}
async function send(message) {
  let timer;
  try {
    return await Promise.race([
      chrome.runtime.sendMessage(message),
      new Promise((_,reject) => { timer = setTimeout(()=>reject(new Error('Background timeout')),5000); })
    ]);
  } finally { clearTimeout(timer); }
}
async function refresh() {
  if (refreshing) return;
  refreshing = true;
  try {
    const data = await send({type:'status'});
    if (!data || typeof data.status !== 'string' || !Array.isArray(data.jobs)) throw new Error('Missing background response');
    status.textContent = data?.status ?? 'Open Scrooge to Connect';
    const next = JSON.stringify(data?.jobs);
    if (next === signature) return; signature = next;
    accounts.replaceChildren();
    for (const job of data?.jobs ?? []) {
      const card = document.createElement('section');
      if (job.candidate) {
        const r = job.candidate;
        for (const [text,cls] of [[new Intl.NumberFormat('en-US',{style:'currency',currency:'USD'}).format(r.available),'balance'],
          [`Organization: ${r.organization}`,'note'],[`Account: ${r.subject}`,'note']]) {
          const p = document.createElement('p'); p.textContent = text; p.className = cls; card.append(p);
        }
        const button = document.createElement('button'); button.textContent = 'Track This Organization';
        button.onclick = async () => {
          button.disabled = true;
          try {
            const result = await send({type:'accept',id:job.id});
            if (!result?.ok) throw new Error('Confirmation unavailable');
            await refresh();
          } catch { unavailable(); }
        };
        card.append(button);
      } else { const p=document.createElement('p'); p.textContent=job.verifying?'Verifying the Selected Organization':'Waiting for Billing Data'; card.append(p); }
      accounts.append(card);
    }
  } catch { unavailable(); }
  finally { refreshing = false; }
}
setInterval(()=>void refresh(),1000);
void refresh();
