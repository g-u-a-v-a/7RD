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
  for (const route of ['/api/status','/api/rooms','/api/messages','/api/pair','/?code=0','/other']) {
    listeners.fetch({request:new Request(origin+route),respondWith:() => assert.fail('unexpected interception')});
  }
  listeners.fetch({request:new Request(origin+'/',{headers:{Authorization:'fixture'}}),
    respondWith:() => assert.fail('credentialed request')});
  console.log('PASS worker ignores API, credentials, queries and unknown paths');
  const nodes = {};
  const html = await (await fetch(origin)).text();
  for (const [,id] of html.matchAll(/id="([^"]+)"/g)) {
    nodes[id] = {value:'', replaceChildren(...rows){this.options=rows;this.value=rows[0]?.value||'';}};
  }
  const storage = new Map();
  const screen = () => {
    const env = {
      crypto:require('node:crypto').webcrypto, navigator:{onLine:true},
      document:{getElementById:id => nodes[id],querySelectorAll:() => Object.values(nodes)},
      window:{addEventListener:(name,fn) => listeners[name]=fn},
      localStorage:{getItem:k => storage.get(k),setItem:(k,v) => storage.set(k,v),removeItem:k => storage.delete(k)},
      Option:function(label,value){this.value=value;},
      fetch:(url,opts) => fetch(origin+url,{...opts,headers:{...opts.headers,Origin:origin}})
    };
    return vm.createContext(env);
  };
  const js = await script('app.js');
  const settle = async env => {
    for(let i=0;i<300 && vm.runInContext('working',env);i++) await new Promise(r => setTimeout(r,10));
    assert.equal(vm.runInContext('working',env),false);
  };
  const env = screen();
  await vm.runInContext(js,env);
  nodes.code.value=code;
  nodes.pair.onsubmit({preventDefault(){}});
  await settle(env);
  assert.equal(nodes.chat.hidden,false);
  assert.equal(nodes.room.options.length,2);
  console.log('PASS pair and list rooms');
  nodes.room.value=nodes.room.options[1].value;
  nodes.message.value='你好 "Sunday"';
  nodes.chat.onsubmit({preventDefault(){}});
  await settle(env);
  assert.equal(nodes.answer.hidden,false);
  assert.equal(nodes.reply.textContent,'合成回覆 · 副室 · 你好 "Sunday"');
  console.log('PASS selected room reply');
  const reopened=screen();
  await vm.runInContext(js,reopened);
  assert.match(nodes.state.textContent,/合成測試/);
  console.log('PASS automatic reconnect');
  listeners.offline();
  assert.equal(nodes.chat.hidden,true);
  assert.match(nodes.state.textContent,/離線/);
  console.log('PASS offline disables chat');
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
