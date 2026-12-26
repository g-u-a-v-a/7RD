'use strict';
const $ = id => document.getElementById(id);
const storageKey = 'sunday-device', sessionKey = 'sunday-chat';
const narrow = window.matchMedia('(max-width:839px)');
let page = '', detail = '';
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
  candidate:'候選已處理或已無法查看。',
  desktop:'請回桌面核對候選與現有版本。',
  task:'這張任務卡已無法查看，請回到任務清單。',
  busy:'目前忙線，請稍後重新連線。', offline:'桌面模型尚未就緒。',
  pair_failed:'配對未成功。請核對數字，過期或連錯五次請在桌面重新產生配對碼。',
  unauthorized:'配對已失效，請重新配對。', room:'聊天室或紀錄已不可用，請重新連線。',
  limit:'本次連線已達上限，請關閉後重新配對。'
};
function layout(open) {
  drawer = open && narrow.matches && !!token;
  $('menu').hidden = !token;
  $('menu').setAttribute('aria-expanded',String(drawer));
  $('sidebar').hidden = !token || (narrow.matches && !drawer);
  $('shade').hidden = !drawer;
  $('body').inert = drawer;
  $('thread').hidden = !!page || !room || !rooms.length;
  $('panel').hidden = !page;
  for (const id of ['tasks','system','candidates']) $(id).setAttribute('aria-current',String(page === id));
  $('refresh').textContent = page ? '重新整理' : '重新連線';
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
  page = detail = '';
  $('cards').replaceChildren();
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
  if (!response.ok) throw Object.assign(new Error(errors[value.error] || '要求未完成，請核對桌面紀錄。'),{code:value.error});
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
    if (page) clearPanel(navigator.onLine ? '載入失敗，請重新整理。' : '離線 · 無法更新');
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
  if (m.kind === 'task' && m.card) {
    const link = document.createElement('button');
    link.textContent = '查看任務卡';
    link.onclick = () => action(() => openPage('tasks',m.card));
    row.append(label,link);
  } else row.append(label, m.kind === 'text' ? m.text : '〔' + kinds[m.kind] + ' · 請在桌面查看〕');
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
    button.setAttribute('aria-current',String(!page && room === r.id));
    button.onclick = () => action(async () => {
      if (!page) return select(r);
      const status = navigator.onLine ? await api('status') : null;
      page = detail = '';
      clearPanel('');
      await select(r);
      if (status && navigator.onLine) showStatus(status);
    });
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
  if (navigator.onLine) await historyPage();
  else $('state').textContent = '離線 · 草稿保留在本機';
}
function clearPanel(message) {
  $('cards').replaceChildren();
  $('hint').textContent = message;
}
function card(title) {
  const row = document.createElement('article'), heading = document.createElement('strong');
  heading.textContent = title;
  row.append(heading);
  $('cards').append(row);
  return row;
}
function taskCard(t) {
  const row = card(t.room + ' · ' + t.title);
  const badge = document.createElement('span'), time = document.createElement('small');
  badge.textContent = t.status;
  badge.className = 'badge';
  badge.setAttribute('data-state',t.status);
  row.append(badge);
  if (t.total != null) row.append('　已核對 ' + t.verified + ' / ' + t.total + ' 步');
  if (t.summary) row.append('\n已核對項目 · ' + t.summary);
  if (t.failed) row.append('\n失敗步驟 · ' + t.failed);
  const stamp = value => value ? new Date(value).toLocaleString('zh-TW') : '無資料';
  time.textContent = '建立　' + stamp(t.created) + '\n更新　' + stamp(t.updated);
  row.append(time);
}
function dismiss() {
  if ($('review').open) $('review').close();
  $('confirm').onclick = null;
  $('excerpt').textContent = '';
}
$('cancel').onclick = $('review').oncancel = dismiss;
function review(c, approve) {
  if (working || !navigator.onLine) return;
  const verb = approve ? '批准' : '拒絕';
  $('decision').textContent = verb + '這筆記憶？';
  $('excerpt').textContent = c.room + ' · ' + c.scope + '\n' + c.summary;
  $('effect').textContent = approve ?
    '批准後整筆記憶立即生效（' + c.scope + '），可影響後續回覆。若摘要截短，請先在桌面核對全文。' :
    '拒絕後這筆候選會移至歷史，不會生效，既有記憶不變。';
  $('confirm').textContent = '確認' + verb;
  $('confirm').className = approve ? '' : 'reject';
  $('confirm').onclick = () => {
    dismiss();
    if (!navigator.onLine) { $('notice').textContent = '離線 · 未送出，候選仍待確認。'; return; }
    return action(async () => {
      $('state').textContent = '正在核對候選…';
      let result;
      try {
        const data = await api('candidate',{id:c.id,action:approve?'approve':'reject',confirm:'yes'});
        if (data.result !== (approve?'approved':'rejected')) throw new Error();
        result = '已' + verb + ' · ' + c.room;
      } catch (e) {
        if (!token) throw e;
        if (!['candidate','desktop','busy'].includes(e.code))
          throw new Error('操作結果未確認，請重新整理核對。系統不會自動重送。');
        result = e.message;
      }
      try { await openPage('candidates'); }
      catch {
        clearPanel('清單更新失敗，請重新整理。');
        $('state').textContent = token ? '無法更新' : '請重新配對';
      }
      $('notice').textContent = result;
    });
  };
  $('review').showModal();
  $('cancel').focus();
}
function candidateCard(c) {
  const row = card(c.room + ' · ' + c.kind);
  const badge = document.createElement('span'), time = document.createElement('small');
  badge.className = 'badge';
  badge.textContent = c.status;
  time.textContent = '建立　' + new Date(c.created).toLocaleString('zh-TW');
  row.append(badge,'　' + c.scope + '\n' + c.summary,time);
  if (!c.reviewable) {
    row.append(c.kind === '摘要' ? '摘要僅供查看' : '請在桌面核對與處理');
    return;
  }
  const choices = document.createElement('div');
  choices.className = 'choices';
  for (const approve of [false,true]) {
    const button = document.createElement('button');
    button.textContent = approve ? '批准…' : '拒絕…';
    button.onclick = () => review(c,approve);
    choices.append(button);
  }
  row.append(choices);
}
function systemCards(s) {
  const usage = (n,max) => n == null ? '無資料' : n + ' / ' + max;
  card('桌面服務').append((s.online ? '在線' : '離線') + ' · ' + (s.busy ? '忙線中' : '未忙線'));
  card('目前模型').append(s.model + '\n' + (s.ready ? '已就緒' : '尚未就緒'));
  card('生物鐘 · 每日用量').append('生成次數　' + usage(s.attempts,s.attemptLimit) +
    '\n推論秒數　' + usage(s.seconds,s.secondsLimit));
  card('生物鐘 · 安靜時段').append(s.quiet == null ? '無資料' : s.quiet ? '時段內' : '時段外');
}
async function openPage(name,id = '') {
  page = name;
  detail = id;
  ready = false;
  showRooms();
  layout(false);
  $('heading').textContent = page === 'candidates' ? '記憶候選' : page === 'system' ? '系統狀態' : detail ? '任務詳情' : '目前任務';
  $('panel').scrollTop = 0;
  $('heading').focus();
  clearPanel('載入中…');
  if (!navigator.onLine) { clearPanel('離線 · 無法更新'); return; }
  const data = await (page === 'system' ? api('status') : detail ? api('task',{id}) : api(page));
  if (!navigator.onLine) { clearPanel('離線 · 無法更新'); return; }
  $('state').textContent = '已連線 · 唯讀';
  if (page === 'candidates') {
    $('state').textContent = '已連線 · 逐筆確認';
    $('hint').textContent = data.limited ? '僅顯示前 24 筆，其他候選請在桌面查看。' :
      data.candidates.length ? '候選尚未生效。請核對來源、適用範圍與摘要。' : '目前沒有待確認候選。';
    data.candidates.forEach(candidateCard);
  } else if (page === 'system') {
    $('hint').textContent = '生物鐘顯示最近一次紀錄，配額僅適用於背景生成。';
    systemCards(data);
  } else {
    const tasks = detail ? [data.task] : data.tasks;
    $('hint').textContent = (detail ? '從選單按「任務」查看清單。' :
      data.limited ? '僅核對前 24 筆任務。其他任務請從聊天紀錄查看。' :
      tasks.length || data.unavailable ? '每間聊天室僅顯示目前綁定的任務。' : '目前沒有綁定的任務。') +
      (data.unavailable ? ' 部分任務無法核對。' : '');
    tasks.forEach(taskCard);
  }
}
for (const name of ['tasks','system','candidates']) $(name).onclick = () => action(() => openPage(name));
async function connect() {
  if (page) return openPage(page,detail);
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
  showStatus(status);
}
function showStatus(status) {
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
  if (!page && $('scroll').scrollTop <= 1 && navigator.onLine) $('older').onclick();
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
  if ($('review').open) {
    dismiss();
    $('notice').textContent = '離線 · 未送出，候選仍待確認。';
  } else if (page === 'candidates') $('notice').textContent = '離線 · 無法審核，回線後會重新核對清單。';
  if (page) clearPanel('離線 · 無法更新');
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
