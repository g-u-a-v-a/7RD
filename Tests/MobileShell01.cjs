// Node built-ins only. Exercise the embedded shell against the isolated preview.
const assert = require('node:assert/strict');
const vm = require('node:vm');
const { spawn } = require('node:child_process');
const { once } = require('node:events');
const { createInterface } = require('node:readline');
const path = require('node:path');

async function verify(origin, code, command) {
  const script = async name => (await fetch(origin + '/' + name)).text();
  const listeners = {};
  const cached = [];
  const cache = {addAll: paths => cached.push(...paths), match: async p => p};
  vm.runInNewContext(await script('sw.js'), {
    URL, self:{location:{origin},addEventListener:(name,fn) => listeners[name]=fn},
    caches:{open:async () => cache}
  });
  let install;
  listeners.install({waitUntil:p => install=p});
  await install;
  assert.deepEqual(cached.sort(), ['/','/app.css','/app.js','/icon.svg','/manifest.webmanifest']);
  console.log('PASS install caches only shell');
  for (const route of ['/api/candidates','/api/candidate','/api/status','/api/tasks','/api/task','/api/history','/api/rooms','/api/messages','/api/pair','/?code=0','/other']) {
    listeners.fetch({request:new Request(origin+route),respondWith:() => assert.fail('unexpected interception')});
  }
  listeners.fetch({request:new Request(origin+'/',{headers:{Authorization:'fixture'}}),
    respondWith:() => assert.fail('credentialed request')});
  console.log('PASS worker ignores API, credentials, queries and unknown paths');
  function element() {
    return {value:'',children:[],scrollHeight:500,focus(){},setAttribute(k,v){this[k]=v;},
      showModal(){this.open=true;},close(){this.open=false;},
      replaceChildren(...rows){this.children=rows;},append(...rows){this.children.push(...rows);},
      prepend(...rows){this.children.unshift(...rows);}};
  }
  const html = await (await fetch(origin)).text();
  const storage = () => {
    const map = new Map();
    return {getItem:k => map.get(k),setItem:(k,v) => map.set(k,v),removeItem:k => map.delete(k)};
  };
  const localStorage=storage(), sessionStorage=storage();
  const keys=[];
  let nodes, drop=false, decisions=0, loseDecision=false;
  const js = await script('app.js');
  async function screen() {
    nodes = {};
    for (const [,id] of html.matchAll(/id="([^"]+)"/g)) nodes[id]=element();
    const env = {
      crypto:require('node:crypto').webcrypto, navigator:{onLine:true},AbortController,
      document:{getElementById:id => nodes[id],querySelectorAll:() => [...Object.values(nodes),...nodes.rooms.children],
        createElement:element},
      window:{addEventListener:(name,fn) => listeners[name]=fn,matchMedia:() => ({matches:true,addEventListener(){}})},
      localStorage,sessionStorage,
      fetch:async (url,opts) => {
        if (url==='/api/candidate') decisions++;
        const response=await fetch(origin+url,{...opts,headers:{...opts.headers,Origin:origin}});
        if (url==='/api/candidate' && loseDecision) {
          loseDecision=false;
          await response.text();
          throw new TypeError('lost decision');
        }
        if (url==='/api/messages') {
          keys.push(opts.headers['Idempotency-Key']);
          if (drop) {
            await response.text();
            drop=false;
            throw new TypeError('lost response');
          }
        }
        return response;
      }
    };
    await vm.runInNewContext(js,env);
    return env;
  }
  const submit={preventDefault(){}};
  const select=i=>nodes.rooms.children[i].onclick();
  const type=value=>{nodes.message.value=value; nodes.message.oninput();};
  const messages=()=>nodes.history.children.map(row=>row.children?.[1]);
  let env=await screen();
  const live=env.fetch;
  env.fetch=async()=>{throw new TypeError('disabled');};
  nodes.code.value='00000000';
  await nodes.pair.onsubmit(submit);
  assert.equal(nodes.pair.hidden,false);
  assert.equal(nodes.send.disabled,true);
  assert.match(nodes.notice.textContent,/連線中斷/);
  console.log('PASS disabled API leaves pairing available');
  env.fetch=live;
  nodes.code.value=code;
  await nodes.pair.onsubmit(submit);
  assert.equal(nodes.thread.hidden,false);
  assert.equal(nodes.rooms.children.length,4);
  console.log('PASS pair and list rooms');
  nodes.menu.onclick();
  assert.equal(nodes.body.inert,true);
  listeners.keydown({key:'Escape'});
  assert.equal(nodes.sidebar.hidden,true);
  console.log('PASS drawer opens and closes');
  type('主室草稿');
  await select(2);
  assert.equal(nodes.message.value,'');
  assert.equal(messages().length,24);
  assert.ok(messages().some(x=>typeof x==='string' && x.includes('桌面查看')));
  await nodes.older.onclick();
  await nodes.older.onclick();
  assert.equal(messages()[0],'航程 1');
  assert.equal(messages().length,57);
  assert.equal(nodes.older.hidden,true);
  console.log('PASS prepend older pages and placeholders');
  await messages().find(x=>x?.textContent==='查看任務卡').onclick();
  assert.equal(nodes.thread.hidden,true);
  assert.equal(nodes.cards.children.length,1);
  assert.equal(nodes.cards.children[0].children[1].textContent,'等待批准');
  console.log('PASS task placeholder opens matching pending card');
  const loading=nodes.tasks.onclick();
  assert.match(nodes.hint.textContent,/載入中/);
  await loading;
  assert.equal(nodes.cards.children.length,4);
  await command('empty');
  await nodes.refresh.onclick();
  assert.match(nodes.hint.textContent,/沒有綁定/);
  assert.equal(nodes.cards.children.length,0);
  console.log('PASS task list loading and empty state');
  await command('failed');
  await nodes.refresh.onclick();
  assert.equal(nodes.cards.children[3].children[1].textContent,'失敗');
  console.log('PASS failure badge');
  await command('alternate');
  await nodes.refresh.onclick();
  assert.equal(nodes.cards.children[0].children[1].textContent,'排隊中');
  await command('busy');
  await command('quiet');
  await nodes.system.onclick();
  assert.match(nodes.cards.children[0].children[1],/忙線/);
  assert.match(nodes.cards.children[2].children[1],/3 \/ 8/);
  assert.equal(nodes.cards.children[3].children[1],'時段內');
  console.log('PASS alternate tasks and background status');
  for (const page of ['system','tasks']) {
    await nodes[page].onclick();
    env.navigator.onLine=false;
    listeners.offline();
    assert.match(nodes.hint.textContent,/離線/);
    assert.equal(nodes.cards.children.length,0);
    env.navigator.onLine=true;
    await command('offline');
    await listeners.online();
    assert.match(nodes.hint.textContent,/失敗/);
    assert.equal(nodes.cards.children.length,0);
    await command('online');
    await nodes.refresh.onclick();
    assert.equal(nodes.cards.children.length,4);
    console.log('PASS offline, error and recovery '+page);
  }
  await command('idle');
  await command('day');
  const loadingCandidates=nodes.candidates.onclick();
  assert.match(nodes.hint.textContent,/載入中/);
  await loadingCandidates;
  const choose=i=>nodes.cards.children[0].children.at(-1).children[i].onclick();
  assert.equal(nodes.cards.children.length,4);
  assert.equal(nodes.cards.children[2].children.at(-1),'摘要僅供查看');
  choose(1);
  assert.equal(nodes.review.open,true);
  assert.match(nodes.excerpt.textContent,/烏龍茶/);
  assert.match(nodes.effect.textContent,/僅本室/);
  nodes.cancel.onclick();
  assert.equal(nodes.review.open,false);
  choose(0);
  assert.match(nodes.effect.textContent,/不會生效/);
  nodes.review.oncancel();
  assert.equal(decisions,0);
  console.log('PASS candidate dialog shows scope and consequences, both cancellations send nothing');
  choose(1);
  env.navigator.onLine=false;
  listeners.offline();
  assert.equal(nodes.review.open,false);
  assert.match(nodes.notice.textContent,/未送出/);
  assert.equal(decisions,0);
  env.navigator.onLine=true;
  await command('offline');
  await listeners.online();
  assert.match(nodes.hint.textContent,/失敗/);
  await command('online');
  await nodes.refresh.onclick();
  assert.equal(nodes.cards.children.length,4);
  console.log('PASS offline cancels review and failed load does not show empty');
  choose(1);
  await command('race');
  await nodes.confirm.onclick();
  assert.match(nodes.notice.textContent,/已處理或/);
  assert.equal(nodes.cards.children.length,3);
  console.log('PASS concurrent desktop decision refreshes without false success');
  choose(0);
  await nodes.confirm.onclick();
  assert.match(nodes.notice.textContent,/已拒絕/);
  assert.equal(nodes.cards.children.length,2);
  await command('candidates');
  await nodes.refresh.onclick();
  choose(1);
  await nodes.confirm.onclick();
  assert.match(nodes.notice.textContent,/已批准/);
  assert.equal(nodes.cards.children.length,3);
  assert.equal(decisions,3);
  console.log('PASS explicit approval and rejection refresh cards');
  choose(0);
  loseDecision=true;
  await nodes.confirm.onclick();
  assert.match(nodes.notice.textContent,/結果未確認/);
  await nodes.refresh.onclick();
  assert.equal(decisions,4);
  assert.equal(nodes.cards.children.length,2);
  console.log('PASS lost decision response requires reconciliation, no replay');
  await command('clear');
  await nodes.refresh.onclick();
  assert.match(nodes.hint.textContent,/沒有待確認/);
  assert.equal(nodes.cards.children.length,0);
  console.log('PASS empty candidate list');
  env.navigator.onLine=false;
  listeners.offline();
  await select(0);
  assert.equal(nodes.message.value,'主室草稿');
  assert.equal(nodes.history.children.length,0);
  assert.equal(nodes.send.disabled,true);
  env.navigator.onLine=true;
  await listeners.online();
  console.log('PASS offline return to chat restores only selected draft');
  await select(1);
  type('你好 "Sunday"');
  await select(0);
  assert.equal(nodes.message.value,'主室草稿');
  await select(1);
  assert.equal(nodes.message.value,'你好 "Sunday"');
  console.log('PASS isolated drafts');
  env.navigator.onLine=false;
  listeners.offline();
  await nodes.chat.onsubmit(submit);
  assert.equal(keys.length,0);
  assert.equal(nodes.send.disabled,true);
  assert.match(nodes.state.textContent,/離線/);
  assert.equal(nodes.message.value,'你好 "Sunday"');
  console.log('PASS offline prevents send and preserves text');
  env.navigator.onLine=true;
  await listeners.online();
  drop=true;
  const sending=nodes.chat.onsubmit(submit);
  assert.match(nodes.state.textContent,/送出中/);
  assert.equal(nodes.send.disabled,true);
  await sending;
  assert.match(nodes.notice.textContent,/未確認/);
  assert.equal(nodes.message.value,'你好 "Sunday"');
  console.log('PASS lost response keeps unconfirmed draft');
  env=await screen();
  assert.match(nodes.state.textContent,/合成測試/);
  assert.equal(nodes.title.textContent,nodes.rooms.children[1].textContent.split('　')[0]);
  assert.equal(nodes.message.value,'你好 "Sunday"');
  assert.equal(nodes.send.textContent,'重試');
  console.log('PASS automatic reconnect restores room and draft');
  await nodes.chat.onsubmit(submit);
  assert.equal(keys.length,2);
  assert.match(keys[0],/^[a-f0-9]{32}$/);
  assert.equal(keys[0],keys[1]);
  assert.equal(messages()[0].textContent,'查看任務卡');
  assert.deepEqual(messages().slice(1),['你好 "Sunday"','合成回覆 · 副室 · 你好 "Sunday"']);
  assert.equal(nodes.message.value,'');
  console.log('PASS retry reuses key and renders one turn');
  await select(0);
  assert.equal(nodes.message.value,'主室草稿');
  await select(1);
  assert.equal(nodes.message.value,'');
  console.log('PASS success clears only sent draft');
  await command('revoke');
  await nodes.refresh.onclick();
  assert.equal(nodes.pair.hidden,false);
  assert.equal(nodes.history.children.length,0);
  assert.equal(localStorage.getItem('sunday-device'),undefined);
  assert.match(nodes.notice.textContent,/配對已失效/);
  console.log('PASS revoked device clears credentials and history');
}

async function main(){
  const child = spawn('powershell.exe',['-NoProfile','-ExecutionPolicy','Bypass','-File',
    path.join(__dirname,'Run-Mobile01.ps1'),'-Preview'],{windowsHide:true,stdio:['pipe','pipe','inherit']});
  const exit=once(child,'exit');
  let verified=false;
  try {
    const lines=createInterface({input:child.stdout});
    for await (const line of lines) {
      const match=line.match(/SYNTHETIC ONLY  (http:\/\/127\.0\.0\.1:\d+)  code (\d{8})/);
      if(!match)continue;
      await verify(match[1],match[2],async name=>{
        const ack=once(lines,'line');
        child.stdin.write(name+'\n');
        assert.match((await ack)[0],/^(online|offline)/);
      });
      verified=true;
      break;
    }
  } finally {
    child.stdin.end('\n');
    await exit;
  }
  assert.ok(verified,'preview failed');
}
main().catch(e => {console.error(e.message);process.exitCode=1;});
