// Node built-ins only. Exercise the embedded shell against the isolated preview.
const assert = require('node:assert/strict');
const vm = require('node:vm');
const { spawn } = require('node:child_process');
const { once } = require('node:events');
const { createInterface } = require('node:readline');
const path = require('node:path');

async function verify(origin, code) {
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
  for (const route of ['/api/status','/api/history','/api/rooms','/api/messages','/api/pair','/?code=0','/other']) {
    listeners.fetch({request:new Request(origin+route),respondWith:() => assert.fail('unexpected interception')});
  }
  listeners.fetch({request:new Request(origin+'/',{headers:{Authorization:'fixture'}}),
    respondWith:() => assert.fail('credentialed request')});
  console.log('PASS worker ignores API, credentials, queries and unknown paths');
  function element() {
    return {value:'',children:[],scrollHeight:500,focus(){},setAttribute(k,v){this[k]=v;},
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
  let nodes, drop=false;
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
        const response=await fetch(origin+url,{...opts,headers:{...opts.headers,Origin:origin}});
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
  assert.ok(messages().some(x=>x.includes('桌面查看')));
  await nodes.older.onclick();
  await nodes.older.onclick();
  assert.equal(messages()[0],'航程 1');
  assert.equal(messages().length,57);
  assert.equal(nodes.older.hidden,true);
  console.log('PASS prepend older pages and placeholders');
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
  assert.deepEqual(messages(),['你好 "Sunday"','合成回覆 · 副室 · 你好 "Sunday"']);
  assert.equal(nodes.message.value,'');
  console.log('PASS retry reuses key and renders one turn');
  await select(0);
  assert.equal(nodes.message.value,'主室草稿');
  await select(1);
  assert.equal(nodes.message.value,'');
  console.log('PASS success clears only sent draft');
}

async function main(){
  const child = spawn('powershell.exe',['-NoProfile','-ExecutionPolicy','Bypass','-File',
    path.join(__dirname,'Run-Mobile01.ps1'),'-Preview'],{windowsHide:true,stdio:['pipe','pipe','inherit']});
  const exit=once(child,'exit');
  let verified=false;
  try {
    for await (const line of createInterface({input:child.stdout})) {
      const match=line.match(/SYNTHETIC ONLY  (http:\/\/127\.0\.0\.1:\d+)  code (\d{8})/);
      if(!match)continue;
      await verify(match[1],match[2]);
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
