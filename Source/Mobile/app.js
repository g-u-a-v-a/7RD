'use strict';
const $ = id => document.getElementById(id);
const storageKey = 'sunday-device';
let token = '', pending, working = false;
try { token = localStorage.getItem(storageKey) || ''; } catch {}
const errors = {
  busy:'目前忙線，請稍後重新連線。', offline:'桌面模型尚未就緒。',
  pair_failed:'配對未成功。請核對數字，過期或連錯五次請在桌面重新啟用。',
  unauthorized:'配對已失效，請重新配對。', room:'聊天室已不可用。',
  limit:'本次連線已達上限，請關閉後重新配對。'
};
async function api(path, data, key) {
  const headers = {};
  if (token) headers.Authorization = 'Bearer ' + token;
  if (data) headers['Content-Type'] = 'application/json';
  if (key) headers['Idempotency-Key'] = key;
  const response = await fetch('/api/' + path, {
    method:data ? 'POST' : 'GET', body:JSON.stringify(data), headers,
    cache:'no-store', credentials:'omit', redirect:'error'
  });
  const value = await response.json();
  if (key && ['busy','offline','room','limit'].includes(value.error)) pending = null;
  if (response.status === 401) {
    token = '';
    pending = null;
    $('answer').hidden = true;
    $('reply').textContent = '';
    $('message').value = '';
    $('room').replaceChildren();
    try { localStorage.removeItem(storageKey); } catch {}
  }
  if (!response.ok) throw new Error(errors[value.error] || '要求未完成，請核對桌面紀錄。');
  return value;
}
async function action(fn) {
  if (working) return;
  working = true;
  $('notice').textContent = '';
  $('answer').hidden = true;
  const controls = document.querySelectorAll('button,select,textarea,input');
  controls.forEach(c => c.disabled = true);
  try { await fn(); }
  catch (e) {
    $('state').textContent = token ? '無法確認連線' : '尚未配對';
    $('notice').textContent = e instanceof TypeError ? '連線中斷，請確認桌面服務。' : e.message;
    if (pending) $('notice').textContent += ' 送出結果未確認，請先核對桌面紀錄。';
    $('chat').hidden = true;
    $('pair').hidden = !!token;
  } finally {
    controls.forEach(c => c.disabled = false);
    working = false;
  }
}
async function connect() {
  $('chat').hidden = true;
  $('pair').hidden = !!token;
  if (!token) {
    $('state').textContent = navigator.onLine ? '尚未配對' : '離線 · 尚未配對';
    return;
  }
  const status = await api('status');
  const {rooms} = await api('rooms');
  const selected = $('room').value;
  $('room').replaceChildren(...rooms.map(r => new Option((r.main?'主室':'副室')+' · '+r.name,r.id)));
  if (rooms.some(r => r.id === selected)) $('room').value = selected;
  else if (selected) {
    $('message').value = '';
    $('answer').hidden = true;
    $('notice').textContent = '原聊天室已不可用，請重新選室。';
  }
  $('state').textContent = '已連線 · ' + status.model + (status.busy?' · 忙線中':status.ready?' · 就緒':' · 尚未就緒');
  $('chat').hidden = !rooms.length || status.busy || !status.ready;
  if (!rooms.length) $('notice').textContent = '沒有可用的聊天室。';
}
$('refresh').onclick = () => action(connect);
$('pair').onsubmit = event => {
  event.preventDefault();
  action(async () => {
    const code = $('code').value;
    $('code').value = '';
    token = (await api('pair',{code})).token;
    try { localStorage.setItem(storageKey,token); }
    catch { $('notice').textContent = '瀏覽器未允許保存配對，僅本頁有效。'; }
    await connect();
  });
};
$('room').onchange = () => {
  $('answer').hidden = true;
  $('message').value = '';
};
$('chat').onsubmit = event => {
  event.preventDefault();
  action(async () => {
    const room = $('room').value, text = $('message').value.trim();
    if (!text) { $('notice').textContent = '請輸入訊息。'; return; }
    if (!pending || pending.room !== room || pending.text !== text) {
      const key = Array.from(crypto.getRandomValues(new Uint8Array(16)),
        n => n.toString(16).padStart(2,'0')).join('');
      pending = {room,text,key};
    }
    $('state').textContent = '等待 Sunday 回覆…';
    const result = await api('messages',{room,text},pending.key);
    pending = null;
    $('reply').textContent = result.reply;
    $('answer').hidden = false;
    $('message').value = '';
    $('state').textContent = '已連線 · 已收到回覆';
  });
};
window.addEventListener('offline', () => {
  $('state').textContent = '離線 · 請重新連線';
  $('chat').hidden = true;
});
window.addEventListener('online', () => action(connect));
if ('serviceWorker' in navigator) navigator.serviceWorker.register('/sw.js').catch(() => {
  $('notice').textContent = '離線外殼無法使用。';
});
action(connect);
