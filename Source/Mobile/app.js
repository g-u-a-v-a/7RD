'use strict';
const $ = id => document.getElementById(id);
const storageKey = 'sunday-device', sessionKey = 'sunday-chat';
const narrow = window.matchMedia('(max-width:839px)');
let token = '', room = '', rooms = [], drafts = {}, next = null;
let working = false, ready = false, drawer = false, request, reconnect = false;
try {
  token = localStorage.getItem(storageKey) || '';
  const saved = JSON.parse(sessionStorage.getItem(sessionKey) || 'null');
  if (token && saved) ({room,drafts} = saved);
} catch {}
function save() {
  try { sessionStorage.setItem(sessionKey,JSON.stringify({room,drafts})); }
  catch { $('notice').textContent = '瀏覽器無法保存草稿，請勿重整。'; }
}
const errors = {
  busy:'目前忙線，請稍後重新連線。', offline:'桌面模型尚未就緒。',
  pair_failed:'配對未成功。請核對數字，過期或連錯五次請在桌面重新啟用。',
  unauthorized:'配對已失效，請重新配對。', room:'聊天室或紀錄已不可用，請重新連線。',
  limit:'本次連線已達上限，請關閉後重新配對。'
};
function layout(open) {
  drawer = open && narrow.matches && rooms.length > 0;
  $('menu').hidden = !rooms.length;
  $('menu').setAttribute('aria-expanded',String(drawer));
  $('sidebar').hidden = !rooms.length || (narrow.matches && !drawer);
  $('shade').hidden = !drawer;
  $('body').inert = drawer;
  $('thread').hidden = !room || !rooms.length;
  $('pair').hidden = !!token;
}
function controls() {
  for (const b of document.querySelectorAll('button,input')) b.disabled = working;
  $('message').readOnly = working;
  $('send').disabled = working || !ready || !navigator.onLine;
  $('send').textContent = drafts[room]?.key ? '重試' : '送出';
  $('older').hidden = !next;
}
function reset() {
  token = room = '';
  rooms = [];
  drafts = {};
  ready = false;
  $('rooms').replaceChildren();
  $('history').replaceChildren();
  $('message').value = $('title').textContent = '';
  try { localStorage.removeItem(storageKey); } catch {}
  try { sessionStorage.removeItem(sessionKey); } catch {}
  layout(false);
}
async function api(path, data, key) {
  const headers = {};
  if (token) headers.Authorization = 'Bearer ' + token;
  if (data) headers['Content-Type'] = 'application/json';
  if (key) headers['Idempotency-Key'] = key;
  const response = await fetch('/api/' + path, {
    method:data ? 'POST' : 'GET', body:JSON.stringify(data), headers,
    cache:'no-store', credentials:'omit', redirect:'error', signal:request.signal
  });
  const value = await response.json();
  if (response.status === 401) reset();
  if (value.error === 'room') {
    $('history').replaceChildren();
    next = null;
  }
  if (!response.ok) throw new Error(errors[value.error] || '要求未完成，請核對桌面紀錄。');
  return value;
}
async function action(fn) {
  if (working) return;
  working = true;
  request = new AbortController();
  $('notice').textContent = '';
  controls();
  try { await fn(); }
  catch (e) {
    ready = false;
    $('state').textContent = !navigator.onLine ? '離線' : token ? '請重新連線' : '尚未配對';
    $('notice').textContent = e instanceof Error && e.name === 'Error' ? e.message : '連線中斷，請確認桌面服務。';
    if (drafts[room]?.key) $('notice').textContent += ' 送出結果未確認，草稿已保留。';
    layout(false);
  } finally {
    working = false;
    controls();
    if (reconnect) { reconnect = false; await action(connect); }
  }
}
const kinds = {image:'圖片',task:'任務卡',attachment:'附件',tool:'工具結果',other:'其他內容'};
function bubble(m) {
  const row = document.createElement('article'), label = document.createElement('strong');
  row.className = m.role;
  label.textContent = (m.role === 'user' ? '你' : m.role === 'tool' ? '工具' : 'Sunday') +
    (m.incomplete ? ' · 未完成' : '');
  row.append(label, m.kind === 'text' ? m.text : '〔' + kinds[m.kind] + ' · 請在桌面查看〕');
  return row;
}
async function historyPage(cursor = '') {
  const page = await api('history',{room,cursor});
  const list = $('history'), view = $('scroll');
  const height = view.scrollHeight, top = view.scrollTop;
  next = page.next;
  $('older').hidden = !next;
  const rows = page.messages.map(bubble);
  if (cursor) list.prepend(...rows);
  else list.replaceChildren(...(rows.length ? rows : ['還沒有訊息']));
  view.scrollTop = cursor ? top + view.scrollHeight - height : view.scrollHeight;
}
function showRooms() {
  $('rooms').replaceChildren(...rooms.map(r => {
    const button = document.createElement('button');
    button.textContent = (r.main ? '固定 · ' : '') + r.name + (drafts[r.id]?.value ? '　草稿' : '');
    button.setAttribute('aria-current',String(room === r.id));
    button.onclick = () => action(() => select(r));
    button.disabled = working;
    return button;
  }));
}
async function select(r) {
  room = r.id;
  next = null;
  $('history').replaceChildren();
  $('title').textContent = r.name;
  $('message').value = drafts[room]?.value || '';
  if (drafts[room]?.key) $('notice').textContent = '上次送出未確認，請先核對紀錄。';
  showRooms();
  layout(false);
  save();
  $('scroll').focus();
  await historyPage();
}
async function connect() {
  ready = false;
  layout(false);
  if (!navigator.onLine || !token) {
    $('state').textContent = navigator.onLine ? '尚未配對' : '離線 · 請重新連線';
    return;
  }
  $('state').textContent = '連線中…';
  const status = await api('status');
  rooms = (await api('rooms')).rooms;
  const original = rooms.find(r => r.id === room);
  if (room && !original) $('notice').textContent = '原聊天室已不可用。';
  if (rooms.length) await select(original || rooms[0]);
  else {
    room = '';
    $('history').replaceChildren();
    $('message').value = '';
    layout(false);
    $('notice').textContent = '沒有可用的聊天室。';
  }
  ready = status.online && status.ready && !status.busy;
  $('state').textContent = '已連線 · ' + status.model + (status.busy?' · 忙線中':ready?' · 就緒':' · 尚未就緒');
}
$('menu').onclick = () => { layout(true); $('close').focus(); };
$('shade').onclick = $('close').onclick = () => { layout(false); $('menu').focus(); };
window.addEventListener('keydown',e => { if (drawer && e.key === 'Escape') $('close').onclick(); });
narrow.addEventListener('change',() => layout(false));
$('refresh').onclick = () => action(connect);
$('pair').onsubmit = event => {
  event.preventDefault();
  return action(async () => {
    const code = $('code').value;
    $('code').value = '';
    token = (await api('pair',{code})).token;
    try { localStorage.setItem(storageKey,token); }
    catch { $('notice').textContent = '瀏覽器未允許保存配對，僅本頁有效。'; }
    await connect();
  });
};
$('older').onclick = () => next && action(() => historyPage(next));
$('scroll').onscroll = () => {
  if ($('scroll').scrollTop <= 1 && navigator.onLine) $('older').onclick();
};
$('message').oninput = () => {
  const value = $('message').value;
  if (!value) delete drafts[room];
  else if (value.trim() !== drafts[room]?.value.trim()) drafts[room] = {value};
  else drafts[room].value = value;
  save();
  showRooms();
  controls();
};
$('message').onkeydown = e => {
  if (!e.isComposing && e.key === 'Enter' && e.ctrlKey) {
    e.preventDefault();
    if (!$('send').disabled) $('chat').requestSubmit();
  }
};
$('chat').onsubmit = event => {
  event.preventDefault();
  if (!ready || !navigator.onLine || !room) return;
  return action(async () => {
    const value = $('message').value, text = value.trim();
    if (!text) { $('notice').textContent = '請輸入訊息。'; return; }
    const pending = drafts[room]?.value.trim() === text ? drafts[room] : {value};
    if (!pending.key) pending.key = Array.from(crypto.getRandomValues(new Uint8Array(16)),
      n => n.toString(16).padStart(2,'0')).join('');
    drafts[room] = pending;
    save();
    $('state').textContent = '送出中 · 等待 Sunday 回覆…';
    await api('messages',{room,text},pending.key);
    delete drafts[room];
    $('message').value = '';
    save();
    showRooms();
    $('state').textContent = '已連線 · 已收到回覆';
    try { await historyPage(); }
    catch (e) {
      if (!token) throw e;
      ready = false;
      $('state').textContent = '已收到回覆 · 更新紀錄失敗，請重新連線';
    }
  });
};
window.addEventListener('offline', () => {
  request?.abort();
  ready = false;
  $('state').textContent = '離線 · 草稿保留在本機';
  controls();
});
window.addEventListener('online', () => {
  if (working) reconnect = true;
  else return action(connect);
});
if ('serviceWorker' in navigator) navigator.serviceWorker.register('/sw.js').catch(() => {
  $('notice').textContent = '離線外殼無法使用。';
});
action(connect);
