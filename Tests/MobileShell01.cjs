// Node built-ins only. Exercise the embedded shell against the isolated preview.
const assert = require('node:assert/strict');
const vm = require('node:vm');
const { spawn } = require('node:child_process');
const { once } = require('node:events');
const { createInterface } = require('node:readline');
const path = require('node:path');
const fs = require('node:fs');

async function verify(origin, code, command) {
  const script = async name => (await fetch(origin + '/' + name)).text();
  const manifest=await (await fetch(origin+'/manifest.webmanifest')).json();
  const sha256=bytes=>require('node:crypto').createHash('sha256').update(bytes).digest('hex');
  const starHashes={
    180:'cf2e9d5b569757878a4490ea9c7b1ef5ef41a262739eb94b91ec3fcde485bdb7',
    192:'adcc78d439354b78a5d4a197753dd552785404594216fd08f2a0fc1f663f9b7b',
    512:'ee6c544e904052847b69cdd1875de90714b0d9532d0f732ef7b094f5ad3ac8b8'
  };
  const html=await script('');
  assert.deepEqual(manifest.icons.map(i=>i.src),['/star-v2-192.png','/star-v2-512.png','/star-v2.svg']);
  assert.ok(html.includes('rel="icon" type="image/svg+xml" href="/star-v2.svg"'));
  assert.ok(html.includes('<img src="/star-v2.svg"'));
  const svg=await fetch(origin+'/star-v2.svg');
  assert.equal(svg.headers.get('content-type'),'image/svg+xml');
  assert.equal(sha256((await svg.text()).replace(/\r\n/g,'\n')),'22b9e61b85e0da445cda5a0c2fb3d0314ae7ff1209e313aac762ef9f5044d037');
  console.log('PASS versioned manifest, favicon and seven-point star SVG');
  for(const size of [180,192,512]){
    const url='/star-v2-'+size+'.png';
    if(size===180)assert.ok(html.includes('rel="apple-touch-icon" sizes="180x180" href="'+url+'"'));
    else assert.ok(manifest.icons.some(i=>i.src===url && i.sizes===size+'x'+size && i.type==='image/png'));
    const res=await fetch(origin+url);
    assert.equal(res.status,200);
    assert.equal(res.headers.get('content-type'),'image/png');
    const png=Buffer.from(await res.arrayBuffer());
    assert.equal(sha256(png),starHashes[size]);
    assert.equal(png.readUInt32BE(16),size);
    assert.equal(png.readUInt32BE(20),size);
  }
  console.log('PASS seven-point star PNG hashes at all three sizes');
  console.log('PASS mobile icon routes and PNG sizes');
  const listeners = {};
  const cached = [], retired = [];
  const cache = {addAll: paths => cached.push(...paths), match: async p => p};
  const workerSource=await script('sw.js');
  assert.doesNotMatch(workerSource,/localStorage|sessionStorage|indexedDB/);
  const version=workerSource.match(/const cacheName = '(sunday-shell-([0-9]+))'/);
  assert.ok(Number(version[2])>=17);
  const lifecycle=[];
  vm.runInNewContext(workerSource, {
    URL, self:{location:{origin},skipWaiting:()=>lifecycle.push(cached.length),clients:{claim:()=>lifecycle.push(retired.length)},addEventListener:(name,fn) => listeners[name]=fn},
    caches:{keys:async()=>['sunday-shell-09','sunday-shell-10','sunday-shell-14',version[1],'sunday-shell-user','other'],
      open:async name => {assert.equal(name,version[1]);return cache;},
      delete:async name => retired.push(name)}
  });
  let install;
  listeners.install({waitUntil:p => install=p});
  await install;
  assert.deepEqual(cached.sort(), ['/','/app.css','/app.js','/star-v2-180.png', '/star-v2-192.png', '/star-v2-512.png', '/star-v2.svg','/manifest.webmanifest'].sort());
  console.log('PASS install caches only shell');
  assert.equal(retired.length,0);
  listeners.activate({waitUntil:p => install=p});
  await install;
  assert.deepEqual(retired,['sunday-shell-09','sunday-shell-10','sunday-shell-14']);
  assert.deepEqual(lifecycle,[8,3]);
  console.log('PASS install before skipWaiting, scoped cleanup before claim, no pairing storage');
  for (const route of cached) {
    let response;
    listeners.fetch({request:new Request(origin+route),respondWith:p => response=p});
    assert.equal(await response,route);
  }
  console.log('PASS new worker retires only old shells at activation and serves cached assets offline');
  for (const route of ['/api/search','/api/manage','/api/candidates','/api/candidate','/api/status','/api/tasks','/api/task','/api/history','/api/rooms','/api/messages','/api/pair','/?code=0','/other']) {
    listeners.fetch({request:new Request(origin+route),respondWith:() => assert.fail('unexpected interception')});
  }
  listeners.fetch({request:new Request(origin+'/',{headers:{Authorization:'fixture'}}),
    respondWith:() => assert.fail('credentialed request')});
  console.log('PASS worker ignores API, credentials, queries and unknown paths');
  function element(tag) {
    return {value:'',children:[],scrollHeight:500,scrollTop:0,clientHeight:500,offsetHeight:500,
      tag, get lastElementChild(){return this.children.at(-1);},
      querySelector(name){
        for(const child of this.children){
          if(child.tag===name)return child;
          const found=child.querySelector?.(name);
          if(found)return found;
        }
        return null;
      },
      style:{setProperty(k,v){this[k]=v;}},classList:{toggle(k,v){this[k]=v;},add(k){this[k]=true;},contains(k){return !!this[k];}},
      set className(value){this.classes=value;this.classList[0]=value.split(' ')[0];},get className(){return this.classes;},
      focus(){},scrollIntoView(opts){this.scrolled=opts.block;},setAttribute(k,v){this[k]=v;},
      showModal(){this.open=true;},close(){this.open=false;},
      replaceChildren(...rows){this.textContent='';this.children=rows;},append(...rows){this.children.push(...rows);},
      prepend(...rows){this.children.unshift(...rows);}};
  }

  const css = await script('app.css');
  assert.match(html,/viewport-fit=cover,interactive-widget=resizes-content/);
  for (const side of ['top','bottom','left','right']) assert.ok(css.includes('env(safe-area-inset-'+side+')'));
  for (const id of ['state','delivery','notice']) assert.match(html,new RegExp('id="'+id+'" role="(status|alert)"'));
  assert.match(html,/<button id="bottom" hidden>回到底部/);
  assert.match(html,/<textarea aria-label="訊息" id="message"/);
  assert.match(css,/input,textarea,button\s*\{[^}]*min-height:46px; min-width:46px/);
  assert.match(css,/textarea\s*\{[^}]*max-height:min\(144px/);
  assert.match(css,/:focus-visible\s*\{[^}]*outline:3px/);
  console.log('PASS chat structure, accessible labels, focus, touch targets and safe viewport');
  const desktop = fs.readFileSync(path.join(__dirname,'../Source/NightPage.xaml'),'utf8');
  for (const name of ['Canvas','Surface','Raised','Ink','Muted','Accent','Focus','Divider','Success','Danger']) {
    const color = desktop.match(new RegExp('x:Key="'+name+'" Color="(#[A-F0-9]+)"'))[1];
    assert.ok(css.includes('--'+name.toLowerCase()+':'+color+';'));
    assert.ok(css.includes('var(--'+name.toLowerCase()+')'));
  }
  console.log('PASS palette matches desktop XAML');
  const storage = () => {
    const map = new Map();
    return {getItem:k => map.get(k),setItem:(k,v) => map.set(k,v),removeItem:k => map.delete(k)};
  };
  const localStorage=storage(), sessionStorage=storage();
  const keys=[];
  let nodes, drop=false, decisions=0, loseDecision=false;
  const js = await script('app.js');
  assert.equal(html.match(/<aside\b/g).length,1);
  assert.match(html,/<aside id="sidebar"[^>]*>[\s\S]*?id="manage"[\s\S]*?id="rooms"[\s\S]*?<\/aside>/);
  assert.match(html,/<main[^>]*>\s*<header><button id="menu" aria-controls="sidebar"/);
  console.log('PASS layout: one shared sidebar and common header');
  const tabIds=['chatTab','tasks','system','candidates'];
  const sidebar=html.match(/<aside\b[\s\S]*?<\/aside>/)[0];
  assert.deepEqual([...sidebar.matchAll(/id="([^"]+)"/g)].map(m=>m[1]),['sidebar','close','manage','rooms']);
  const tabs=html.match(/<nav id="tabs"[^>]* hidden>([\s\S]*?)<\/nav>\s*<\/main>/)[1];
  assert.deepEqual([...tabs.matchAll(/<button id="([^"]+)"><svg aria-hidden="true"[^>]*>.*?<\/svg>([^<]+)<\/button>/g)].map(m=>m.slice(1)),
    tabIds.map((id,i)=>[id,['聊天','任務','系統狀態','記憶候選'][i]]));
  for(const id of [...tabIds,'manage','rooms']) assert.equal(html.split('id="'+id+'"').length,2);
  assert.match(html,/<button id="search" aria-haspopup="dialog">搜尋<\/button>/);
  assert.match(html,/<dialog id="finder"/);
  assert.match(html,/<section id="panel" hidden>[\s\S]*?<button id="createRoom" hidden>/);
  assert.match(html,/<span id="taskSummary">/);
  console.log('PASS bottom navigation destinations and room-only drawer');
  assert.match(html,/id="composer"[\s\S]*?id="tabs"/);
  assert.match(css,/#tabs \{[^}]*repeat\(4,1fr\)[^}]*flex:none[^}]*margin-top:auto/);
  assert.match(css,/#tabs button \{[^}]*min-height:50px/);
  assert.match(css,/#thread \{[^}]*flex:1[^}]*min-height:0/);
  assert.match(css,/#scroll \{ overflow:auto; flex:1/);
  assert.match(css,/body\.compact:has\(#message:focus\) #tabs \{ display:none/);
  assert.match(css,/button\[aria-current=true\] \{ background:var\(--accent\)/);
  console.log('PASS bottom navigation sizing, selection and compact keyboard layout');
  const mobile=css.match(/@media\(max-width:1024px\)\{([\s\S]*?)\n\}/)[1];
  assert.match(mobile,/main\s*\{[^}]*max-width:none/);
  assert.match(mobile,/aside\s*\{[^}]*position:fixed[^}]*width:min\(82vw,20rem\)/);
  assert.match(mobile,/#menu,#close,#shade\s*\{ display:block/);
  assert.doesNotMatch(mobile,/#history article\s*\{ max-width:96%/);
  assert.match(css,/#history article\.user\s*\{ align-self:flex-end; align-items:flex-end/);
  console.log('PASS layout: full width chat, bubbles and overlay drawer');
  assert.doesNotMatch(css,/min-width:\s*min\(\s*40%,\s*12rem\)/);
  assert.match(css,/#history \{ display:flex; flex-direction:column; justify-content:flex-start/);
  assert.doesNotMatch(css,/#history[^{]*\{[^}]*(?:order:\s*1\b|row-reverse|margin-top:\s*auto|justify-content:\s*flex-end)/);
  assert.match(css,/#history article \{[^}]*flex-direction:column;[^}]*gap:2px; width:fit-content; min-width:0; max-width:85%/);
  assert.match(css,/#history \.bubble \{ width:fit-content; max-width:100%;[^}]*padding:7px 12px; line-height:1\.5/);
  assert.match(css,/#history strong \{ font-size:\.75rem; line-height:1\.25/);
  assert.doesNotMatch(css,/#history strong\s*\{[^}]*display:flex/);
  assert.match(css,/#history \.bubble \{[^}]*display:flow-root/);
  assert.match(css,/#history \.message-meta \{ float:right; margin:9px 0 0 8px; font-size:\.6875rem; line-height:1\.1/);
  assert.match(css,/#history article \+ article \{ margin-top:10px/);
  assert.match(css,/#history article\.continued \{ margin-top:4px/);
  assert.match(js,/row\.append\(label,content\)/);
  assert.match(js,/!force && list\.children\.length && !nearBottom\(view\)/);
  assert.match(js,/updateTimes\(\);\s*bottom\(\);/);
  assert.match(js,/groupMessage\(rows\[rows\.length-1\],list\.children\[0\]\)/);
  assert.equal((mobile.match(/max\(5px,env\(safe-area-inset-(left|right)\)\)/g)||[]).length,2);
  assert.match(css,/#chat \{ padding-top:3px; gap:5px/);
  assert.match(css,/#send,#message \{ min-height:42px; padding-block:6px/);
  console.log('PASS compact content bubbles, metadata, gutters and composer');
  let reloads=0, checks=0;
  const worker={controller:{},addEventListener:(name,fn)=>listeners[name]=fn,
    register:async()=>({update:async()=>checks++})};
  async function screen() {
    nodes = {};
    for (const [,id] of html.matchAll(/id="([^"]+)"/g)) nodes[id]=element();
    const env = {
      crypto:require('node:crypto').webcrypto, navigator:{onLine:true,serviceWorker:worker},AbortController,
      setTimeout,clearTimeout,setInterval:(fn,ms)=>{if(ms===3600000)return; listeners.tick=fn;assert.equal(ms,15000);},
      document:{body:element(),addEventListener:(name,fn)=>listeners[name]=fn,getElementById:id => nodes[id],
        querySelectorAll:s => s==='#history time' ? [] : [...Object.values(nodes),...nodes.rooms.children],
        createElement:element},
      window:{ResizeObserver:class {constructor(fn){listeners.resizeThread=fn;} observe(view){assert.equal(view,nodes.scroll);}},
        location:{reload:()=>reloads++},innerHeight:640,visualViewport:{height:640,scale:1,addEventListener:(name,fn)=>listeners['visual'+name]=fn},
        addEventListener:(name,fn) => listeners[name]=fn,matchMedia:query => {
          assert.equal(query,'(max-width:1024px)');
          return listeners.media={matches:true,addEventListener(name,fn){listeners[name]=fn;}};
        }},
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
  const messages=()=>nodes.history.children.map(row=>row.lastElementChild.children[0]);
  let env=await screen();
  const selected=id=>assert.deepEqual([...tabIds,'manage'].filter(key=>nodes[key]['aria-current']==='true'),[id]);
  assert.equal(nodes.tabs.hidden,true);
  listeners.controllerchange();
  assert.equal(reloads,0);
  nodes.updateShell.onclick(); nodes.updateShell.onclick();
  assert.equal(reloads,1);
  console.log('PASS only one explicit reload');
  reloads=0;
  env=await screen();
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
  assert.equal(nodes.tabs.hidden,false);
  selected('chatTab');
  console.log('PASS bottom navigation appears after pairing with chat selected');
  const paired=localStorage.getItem('sunday-device');
  assert.ok(paired);
  listeners.focus();
  assert.equal(checks,1);
  type('合成草稿');
  listeners.controllerchange();
  assert.equal(nodes.updateShell.hidden,false);
  nodes.updateShell.onclick();
  assert.equal(reloads,0);
  assert.equal(nodes.message.value,'合成草稿');
  assert.equal(localStorage.getItem('sunday-device'),paired);
  type('');
  console.log('PASS foreground update prompts and protects draft and token');
  assert.match(nodes.state.textContent,/已連線 · 閒置/);
  assert.match(nodes.taskSummary.textContent,/任務 · /);
  await command('busy');
  await listeners.tick();
  assert.match(nodes.state.textContent,/忙線中/);
  assert.equal(nodes.send.disabled,true);
  await command('idle');
  await command('offline');
  await listeners.tick();
  assert.match(nodes.state.textContent,/斷線/);
  assert.doesNotMatch(nodes.state.textContent,/合成測試/);
  assert.equal(nodes.taskSummary.textContent,'任務待更新');
  await command('online');
  const recovering=listeners.tick();
  assert.match(nodes.state.textContent,/重連中/);
  await recovering;
  assert.match(nodes.state.textContent,/閒置/);
  assert.equal(nodes.send.disabled,false);
  console.log('PASS status probes reflect busy, disconnect, invalidation and recovery');
  const today=new Date(2026,11,28,0,1);
  assert.equal(env.stamp(today,today),'00:01');
  assert.equal(env.stamp(new Date(2026,11,27,23,58),today),'2026/12/27 23:58');
  const codeBlock=env.bubble({kind:'text',role:'assistant',text:'前\n```<img src=x>\n  x```後'});
  assert.equal(codeBlock.children[1].children[1].textContent,'<img src=x>\n  x');
  const metaOf=row=>row.lastElementChild.lastElementChild;
  assert.equal(metaOf(codeBlock).children[0],'時間未知');
  const attachment=env.bubble({role:'user',kind:'attachment'}).children[1];
  assert.equal(attachment.className,'bubble placeholder');
  assert.match(css,/#history \.placeholder \{ font-size:\.875rem; line-height:1\.5; padding-block:7px/);
  console.log('PASS compact attachment placeholder');
  const past=env.bubble({role:'tool',kind:'tool',created:new Date(2020,0,2,3,4).toISOString()});
  assert.equal(metaOf(past).children[0].textContent,'2020/01/02 03:04');
  console.log('PASS local time, previous day and literal fenced code');
  const timed=(minute,role='assistant',incomplete=false)=>env.bubble({
    kind:'text',text:'合成',role,incomplete,created:new Date(2026,11,27,23,minute).toISOString()
  });
  for (const role of ['assistant','user']) {
    const first=timed(0,role), second=timed(5,role);
    env.groupMessage(first,second);
    assert.equal(first.children[0].textContent,role==='user'?'你':'Sunday');
    assert.equal(first.children[0].children.length,0);
    assert.equal(metaOf(first).className,'message-meta');
    assert.equal(second.classList.continued,true);
    assert.equal(second.children.length,1);
    assert.equal(second.children[0].className,'bubble');
    assert.match(metaOf(second).children[0].textContent,/23:05$/);
    const third=timed(6,role);
    env.groupMessage(second,third);
    assert.equal(third.querySelector('strong'),null);
  }
  const unfinished=timed(1,'assistant',true);
  assert.equal(unfinished.children[0].textContent,'Sunday');
  assert.equal(metaOf(unfinished).textContent,'未完成 · ');
  assert.equal(metaOf(unfinished).children[0].tag,'time');
  console.log('PASS trailing bubble time and incomplete status without repeated name rows');
  for (const [prev,row] of [[timed(0),timed(6)],[timed(59),timed(60)],[timed(5),timed(4)],
    [timed(0),timed(1,'user')],[timed(0),timed(1,'assistant',true)],[codeBlock,timed(1)]]) {
    env.groupMessage(prev,row);
    assert.ok(!row.classList.continued && row.children[0].textContent);
  }
  console.log('PASS consecutive names, per-message times and group boundaries');
  assert.equal(nodes.scroll.scrollTop,0);
  listeners.resizeThread();
  Object.assign(nodes.scroll,{scrollHeight:1000,clientHeight:400,scrollTop:452});
  listeners.resizeThread();
  assert.equal(nodes.scroll.scrollTop,600);
  Object.assign(nodes.scroll,{clientHeight:300,scrollTop:551});
  listeners.resizeThread();
  assert.equal(nodes.scroll.scrollTop,551);
  Object.assign(nodes.scroll,{scrollHeight:500,clientHeight:500,scrollTop:0});
  console.log('PASS short history starts at top and thread shrink respects reading position');
  Object.assign(env.window.visualViewport,{height:280,offsetTop:17});
  listeners.visualresize();
  assert.equal(env.document.body.style['--screen'],'280px');
  assert.equal(env.document.body.style['--offset'],'17px');
  assert.equal(env.document.body.classList.compact,true);
  nodes.message.scrollHeight=108;
  type('第一行\n第二行');
  assert.equal(nodes.message.style.height,'108px');
  let submits=0;
  nodes.chat.requestSubmit=()=>submits++;
  for (const flags of [{},{ctrlKey:true,isComposing:true},{ctrlKey:true,keyCode:229}])
    nodes.message.onkeydown({key:'Enter',...flags});
  assert.equal(submits,0);
  nodes.message.onkeydown({key:'Enter',ctrlKey:true,...submit});
  assert.equal(submits,1);
  console.log('PASS visual viewport, growing input, newline and IME guard');
  nodes.menu.onclick();
  assert.equal(nodes.body.inert,true);
  listeners.keydown({key:'Escape'});
  assert.equal(nodes.sidebar.hidden,true);
  console.log('PASS drawer opens and closes');
  const checkDrawer=(open,wide=false)=>{
    assert.equal(nodes.sidebar.hidden,!open && !wide);
    assert.equal(nodes.shade.hidden,!open);
    assert.equal(nodes.body.inert,open);
    assert.equal(nodes.menu['aria-expanded'],String(open));
  };
  for(const id of ['shade','close']){
    nodes.menu.onclick();
    checkDrawer(true);
    nodes[id].onclick();
    checkDrawer(false);
  }
  console.log('PASS layout: backdrop and close restore chat interaction');
  nodes.menu.onclick();
  await nodes.manage.onclick();
  checkDrawer(false);
  assert.equal(nodes.panel.hidden,false);
  assert.equal(nodes.menu.hidden,false);
  assert.equal(nodes.manage['aria-current'],'true');
  selected('manage');
  assert.ok(nodes.rooms.children.every(b=>b['aria-current']==='false'));
  nodes.menu.onclick();
  checkDrawer(true);
  console.log('PASS layout: management reopens shared navigation');
  listeners.media.matches=false;
  listeners.change();
  checkDrawer(false,true);
  listeners.media.matches=true;
  listeners.change();
  checkDrawer(false);
  assert.equal(nodes.manage['aria-current'],'true');
  console.log('PASS layout: resize keeps management selected and resets drawer');
  nodes.menu.onclick();
  await select(0);
  checkDrawer(false);
  assert.equal(nodes.thread.hidden,false);
  assert.equal(nodes.panel.hidden,true);
  assert.equal(nodes.manage['aria-current'],'false');
  assert.equal(nodes.rooms.children[0]['aria-current'],'true');
  console.log('PASS layout: switching to a room restores chat and selection');
  type('主室草稿');
  await select(2);
  assert.equal(nodes.message.value,'');
  assert.equal(messages().length,24);
  const roomTitle=nodes.title.textContent;
  type('分頁草稿');
  for (const id of ['tasks','system','candidates']) {
    await nodes[id].onclick();
    selected(id);
    assert.equal(nodes.thread.hidden,true);
    assert.equal(nodes.panel.hidden,false);
  }
  await nodes.chatTab.onclick();
  selected('chatTab');
  assert.equal(nodes.title.textContent,roomTitle);
  assert.equal(nodes.rooms.children[2]['aria-current'],'true');
  assert.equal(nodes.message.value,'分頁草稿');
  type('');
  console.log('PASS bottom navigation returns to previous room and draft');
  const transcript=messages();
  await nodes.tasks.onclick();
  env.navigator.onLine=false;
  listeners.offline();
  await nodes.chatTab.onclick();
  selected('chatTab');
  assert.deepEqual(messages(),transcript);
  assert.equal(nodes.send.disabled,true);
  env.navigator.onLine=true;
  await listeners.online();
  console.log('PASS offline return keeps loaded chat history');
  assert.ok(messages().some(x=>typeof x==='string' && x.includes('桌面查看')));
  nodes.search.onclick();
  assert.equal(nodes.finder.open,true);
  const saved=sessionStorage.getItem('sunday-chat');
  nodes.query.value='不存在';
  await nodes.searchForm.onsubmit(submit);
  assert.match(nodes.searchStatus.textContent,/找不到/);
  nodes.query.value='航程';
  await nodes.searchForm.onsubmit(submit);
  assert.equal(nodes.results.children.length,24);
  assert.match(nodes.searchStatus.textContent,/最新 24/);
  assert.equal(nodes.results.children[0].children[1],'航程 53');
  assert.match(nodes.results.children[0].children[0].textContent,/你.*時間未知/);
  nodes.query.oninput();
  assert.equal(nodes.results.children.length,0);
  console.log('PASS search no matches, capped hits and legacy timestamps');
  nodes.query.value='航程 20';
  await nodes.searchForm.onsubmit(submit);
  await nodes.results.children[0].onclick();
  assert.equal(nodes.finder.open,false);
  assert.equal(nodes.query.value,'');
  assert.equal(nodes.results.children.length,0);
  assert.equal(sessionStorage.getItem('sunday-chat'),saved);
  assert.equal(keys.length,0);
  const focused=nodes.history.children.find(row=>row.classList.match);
  assert.equal(focused.lastElementChild.children[0],'航程 20');
  assert.equal(focused.scrolled,'center');
  await nodes.older.onclick();
  assert.equal(messages()[0],'航程 1');
  assert.equal(nodes.bottom.hidden,false);
  await nodes.bottom.onclick();
  assert.equal(messages().length,24);
  assert.ok(messages().includes('航程 53'));
  console.log('PASS search jumps to exact older hit, pages and returns without sending or saving');
  await nodes.older.onclick();
  await nodes.older.onclick();
  assert.equal(messages()[0],'航程 1');
  assert.equal(messages().length,57);
  assert.equal(nodes.older.hidden,true);
  console.log('PASS prepend older pages and placeholders');
  const view=nodes.scroll;
  Object.assign(view,{scrollHeight:1200,clientHeight:400,scrollTop:752});
  assert.equal(env.nearBottom(),true);
  view.scrollTop--;
  assert.equal(env.nearBottom(),false);
  view.onscroll();
  assert.equal(nodes.bottom.hidden,false);
  await nodes.refresh.onclick();
  assert.equal(view.scrollTop,751);
  assert.equal(messages().length,57);
  assert.match(nodes.bottom.textContent,/更新/);
  await nodes.bottom.onclick();
  assert.equal(view.scrollTop,800);
  assert.equal(messages().length,24);
  assert.equal(nodes.bottom.hidden,true);
  await nodes.older.onclick();
  await nodes.older.onclick();
  console.log('PASS 48px boundary, reconnect preserves older pages until explicit jump');
  await messages().find(x=>x?.textContent==='查看任務卡').onclick();
  assert.equal(nodes.thread.hidden,true);
  assert.equal(nodes.cards.children.length,1);
  assert.equal(nodes.cards.children[0].children[1].textContent,'等待批准');
  console.log('PASS task placeholder opens matching pending card');
  selected('tasks');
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
  assert.match(nodes.delivery.textContent,/未送出/);
  assert.equal(nodes.message.value,'你好 "Sunday"');
  console.log('PASS offline prevents send and preserves text');
  env.navigator.onLine=true;
  await listeners.online();
  drop=true;
  const sending=nodes.chat.onsubmit(submit);
  listeners.controllerchange();
  nodes.updateShell.onclick();
  assert.equal(reloads,0);
  assert.match(nodes.notice.textContent,/操作完成/);
  console.log('PASS no reload during send');
  await nodes.chat.onsubmit(submit);
  assert.match(nodes.state.textContent,/送出中/);
  assert.equal(nodes.send.disabled,true);
  await sending;
  assert.match(nodes.notice.textContent,/未確認/);
  assert.equal(keys.length,1);
  assert.match(nodes.delivery.textContent,/未確認/);
  assert.equal(nodes.message.value,'你好 "Sunday"');
  console.log('PASS lost response keeps unconfirmed draft');
  env=await screen();
  assert.match(nodes.state.textContent,/合成測試/);
  assert.equal(nodes.title.textContent,nodes.rooms.children[1].textContent.split('　')[0]);
  assert.equal(nodes.message.value,'你好 "Sunday"');
  assert.equal(nodes.send.textContent,'重試');
  await listeners.tick();
  assert.equal(keys.length,1);
  console.log('PASS automatic reconnect restores room and draft');
  await nodes.chat.onsubmit(submit);
  assert.equal(keys.length,2);
  assert.match(keys[0],/^[a-f0-9]{32}$/);
  assert.equal(keys[0],keys[1]);
  assert.equal(messages()[0].textContent,'查看任務卡');
  assert.deepEqual(messages().slice(1),['你好 "Sunday"','合成回覆 · 副室 · 你好 "Sunday"']);
  assert.equal(metaOf(nodes.history.children[0]).children[0],'時間未知');
  for (const row of nodes.history.children.slice(1)) {
    const time=metaOf(row).children[0];
    assert.ok(time.dateTime.endsWith('Z'));
    assert.equal(time.textContent,env.stamp(new Date(time.dateTime)));
  }
  assert.doesNotMatch(nodes.synced.textContent,/無原始時間/);
  console.log('PASS per-message history times alongside unknown legacy card');
  assert.equal(nodes.delivery.textContent,'');
  assert.equal(nodes.message.value,'');
  console.log('PASS retry reuses key and renders one turn');
  await select(0);
  assert.equal(nodes.message.value,'主室草稿');
  await select(1);
  assert.equal(nodes.message.value,'');
  console.log('PASS success clears only sent draft');
  const transport=env.fetch;
  type('服務忙線');
  env.fetch=async (url,opts)=>url==='/api/messages' ?
    Response.json({error:'busy'},{status:409}) : transport(url,opts);
  await nodes.chat.onsubmit(submit);
  assert.match(nodes.delivery.textContent,/未送出/);
  assert.match(nodes.notice.textContent,/忙線/);
  assert.equal(nodes.message.value,'服務忙線');
  assert.equal(nodes.send.textContent,'送出');
  env.fetch=transport;
  await nodes.refresh.onclick();
  assert.equal(keys.length,2);
  console.log('PASS explicit busy rejection stays unsent without replay');
  type('翻閱時收到回覆');
  const active=nodes.chat.onsubmit(submit);
  Object.assign(nodes.scroll,{scrollHeight:1600,clientHeight:300,scrollTop:340});
  nodes.scroll.onscroll();
  await active;
  assert.equal(nodes.scroll.scrollTop,340);
  assert.match(nodes.bottom.textContent,/更新/);
  assert.equal(nodes.message.value,'');
  await nodes.bottom.onclick();
  assert.equal(messages().at(-1),'合成回覆 · 副室 · 翻閱時收到回覆');
  assert.equal(keys.length,3);
  console.log('PASS reading during send defers the reply without losing it');
  let resume;
  env.fetch=async (url,opts)=>{
    if(url==='/api/status') await new Promise(resolve=>resume=resolve);
    return transport(url,opts);
  };
  const pending=listeners.tick();
  env.navigator.onLine=false;
  listeners.offline();
  resume();
  await pending;
  assert.equal(nodes.send.disabled,true);
  assert.match(nodes.state.textContent,/離線/);
  env.fetch=transport;
  env.navigator.onLine=true;
  await listeners.online();
  assert.equal(keys.length,3);
  console.log('PASS late probe cannot overwrite offline or replay on recovery');
  await nodes.manage.onclick();
  const cards=()=>nodes.cards.children;
  const edit=(row,i)=>row.children.at(-1).children[i].onclick();
  const saveRoom=()=>nodes.roomForm.onsubmit(submit);
  assert.equal(cards().length,5);
  assert.match(cards()[0].children.at(-1),/固定/);
  assert.deepEqual(cards().at(-1).children.at(-1).children.map(b=>b.textContent),['改名','取消封存']);
  console.log('PASS main has no edits and archive has no delete');
  nodes.createRoom.onclick();
  const roomKeys=[];
  env.fetch=async (url,opts)=>{
    const response=await transport(url,opts);
    if(url==='/api/manage' && opts.method==='POST'){
      roomKeys.push(opts.headers['Idempotency-Key']);
      if(roomKeys.length===1){await response.text();throw new TypeError('lost response');}
    }
    return response;
  };
  env.navigator.onLine=false;
  listeners.offline();
  await saveRoom();
  assert.match(nodes.editError.textContent,/離線/);
  assert.equal(roomKeys.length,0);
  assert.equal(cards().length,5);
  env.navigator.onLine=true;
  await listeners.online();
  assert.equal(roomKeys.length,0);
  console.log('PASS offline edit preserves list without automatic replay');
  await Promise.all([saveRoom(),saveRoom()]);
  assert.match(nodes.editError.textContent,/未確認/);
  assert.equal(cards().length,5);
  assert.equal(roomKeys.length,1);
  await saveRoom();
  assert.equal(roomKeys[0],roomKeys[1]);
  assert.equal(cards().length,6);
  assert.equal(nodes.rooms.children.length,5);
  console.log('PASS lost create response and double submit create one room');
  edit(cards()[1],0);
  nodes.roomName.value='   ';
  await saveRoom();
  assert.match(nodes.editError.textContent,/空白/);
  nodes.roomName.value=' 合成新副室 ';
  await command('busy');
  await saveRoom();
  assert.match(nodes.editError.textContent,/忙線/);
  assert.equal(nodes.roomName.value,' 合成新副室 ');
  await command('idle');
  await saveRoom();
  assert.equal(nodes.rooms.children[1].textContent,'合成新副室');
  console.log('PASS rename keeps input on rejection and updates sidebar after retry');
  await select(1);
  type('保留副室草稿');
  await nodes.manage.onclick();
  edit(cards()[1],1);
  await saveRoom();
  assert.equal(nodes.rooms.children.length,4);
  await nodes.chatTab.onclick();
  assert.equal(nodes.rooms.children[0]['aria-current'],'true');
  assert.equal(nodes.thread.hidden,false);
  await nodes.manage.onclick();
  console.log('PASS chat tab falls back to active room after archive');
  const archived=cards().find(row=>row.children[0].textContent==='合成新副室');
  assert.match(archived.children[1],/無法傳送/);
  edit(archived,1);
  await saveRoom();
  assert.equal(nodes.rooms.children.length,5);
  await select(1);
  assert.equal(nodes.message.value,'保留副室草稿');
  assert.equal(nodes.send.disabled,false);
  console.log('PASS archive removes chat and restore retains its draft');
  await select(3);
  nodes.search.onclick();
  nodes.query.value='航程';
  await nodes.searchForm.onsubmit(submit);
  assert.ok(nodes.results.children.length);
  await command('revoke');
  await listeners.tick();
  assert.equal(nodes.finder.open,false);
  assert.equal(nodes.query.value,'');
  assert.equal(nodes.results.children.length,0);
  console.log('PASS revocation clears open search and results');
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
main().catch(e => {console.error(e.stack);process.exitCode=1;});
