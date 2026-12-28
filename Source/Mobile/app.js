'use strict';
const $ = id => document.getElementById(id);
const storageKey = 'sunday-device', sessionKey = 'sunday-chat';
const narrow = window.matchMedia('(max-width:1024px)');
const pages = ['tasks','system','candidates','manage'];
let page = '', detail = '';
let token = '', room = '', rooms = [], drafts = {}, next = null;
let working = false, ready = false, drawer = false, request, reconnect = false;
let sending = false, disconnected = false, probe, deferred = false;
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
  target:'副室已不可用，請重新整理聊天室清單。',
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
  $('tabs').hidden = !token;
  $('chatTab').setAttribute('aria-current',String(!page));
  $('menu').setAttribute('aria-expanded',String(drawer));
  $('sidebar').hidden = !token || (narrow.matches && !drawer);
  $('shade').hidden = !drawer;
  $('body').inert = drawer;
  $('thread').hidden = !!page || !room || !rooms.length;
  $('panel').hidden = !page;
  for (const id of pages) $(id).setAttribute('aria-current',String(page === id));
  $('createRoom').hidden = page !== 'manage';
  $('refresh').textContent = page ? '重新整理' : '重新連線';
  $('pair').hidden = !!token;
}
function controls() {
  for (const b of document.querySelectorAll('button,input')) b.disabled = working;
  $('message').readOnly = sending;
  $('send').disabled = working || !ready || !navigator.onLine;
  const draft = drafts[room];
  $('send').textContent = sending ? '送出中' : draft?.key ? '重試' : '送出';
  $('delivery').textContent = sending ? '' : draft?.key ? '結果未確認 · 請核對紀錄，重試沿用原請求' :
    draft?.value && (!ready || !navigator.onLine) ? '未送出 · 草稿保留，就緒後請手動送出' : '';
  $('older').hidden = !next;
}
function reset() {
  closeSearch();
  synced = null;
  disconnected = deferred = false;
  next = null;
  dismiss();
  closeEditor();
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
async function api(path, data, key, controller = request) {
  const headers = {};
  if (token) headers.Authorization = 'Bearer ' + token;
  if (data) headers['Content-Type'] = 'application/json';
  if (key) headers['Idempotency-Key'] = key;
  const timeout = setTimeout(() => controller.abort(),path === 'messages' ? 255000 : 15000);
  let response, value;
  try {
    response = await fetch('/api/' + path, {
      method:data ? 'POST' : 'GET', body:JSON.stringify(data), headers,
      cache:'no-store', credentials:'omit', redirect:'error', signal:controller.signal
    });
    value = await response.json();
    controller.signal.throwIfAborted();
  } finally { clearTimeout(timeout); }
  if (response.status === 401) reset();
  if (value.error === 'room') {
    $('history').replaceChildren();
    synced = null;
    $('synced').textContent = '';
    $('bottom').hidden = true;
    deferred = false;
    next = null;
  }
  if (!response.ok) throw Object.assign(new Error(errors[value.error] || '要求未完成，請核對桌面紀錄。'),{code:value.error});
  return value;
}
async function action(fn) {
  if (working) return;
  probe?.abort();
  probe = null;
  working = true;
  request = new AbortController();
  $('notice').textContent = '';
  controls();
  try { await fn(); }
  catch (e) {
    closeSearch();
    if (page) clearPanel(navigator.onLine ? '載入失敗，請重新整理。' : '離線 · 無法更新');
    unavailable(e);
    $('notice').textContent = e instanceof Error && e.name === 'Error' ? e.message : '連線中斷，請確認桌面服務。';
    if (drafts[room]?.key) $('notice').textContent += ' 送出結果未確認，草稿已保留。';
    layout(false);
  } finally {
    sending = false;
    working = false;
    controls();
    if (reconnect) { reconnect = false; await action(connect); }
  }
}
const kinds = {image:'圖片',task:'任務卡',attachment:'附件',tool:'工具結果',other:'其他內容'};
function stamp(date, today = new Date()) {
  const two = n => String(n).padStart(2,'0');
  const day = date.toDateString() === today.toDateString() ? '' :
    date.getFullYear() + '/' + two(date.getMonth()+1) + '/' + two(date.getDate()) + ' ';
  return day + two(date.getHours()) + ':' + two(date.getMinutes());
}
function messageName(m) {
  const label = document.createElement('strong');
  label.textContent = m.role === 'user' ? '你' : m.role === 'tool' ? '工具' : 'Sunday';
  return label;
}
function messageTime(m) {
  const date = m.created ? new Date(m.created) : null;
  if (!date || !Number.isFinite(date.getTime())) return null;
  const time = document.createElement('time');
  time.dateTime = date.toISOString();
  time.textContent = stamp(date);
  return time;
}
function messageLabel(m) {
  const label = messageName(m), time = messageTime(m);
  if (m.incomplete) label.textContent += ' · 未完成';
  if (time) label.append(time);
  else label.textContent += ' · 時間未知';
  return label;
}
function bubble(m) {
  const row = document.createElement('article'), label = messageName(m);
  row.className = m.role;
  if (m.incomplete) row.classList.add('incomplete');
  const content = document.createElement('div');
  content.className = 'bubble';
  row.append(label,content);
  if (m.kind === 'task' && m.card) {
    const link = document.createElement('button');
    link.textContent = '查看任務卡';
    link.onclick = () => action(() => openPage('tasks',m.card));
    content.append(link);
  } else if (m.kind === 'text' && m.text.includes('```')) {
    for (const [i,part] of m.text.split('```').entries()) {
      if (i % 2 === 0) content.append(part);
      else {
        const code = document.createElement('code');
        code.textContent = part;
        content.append(code);
      }
    }
  } else {
    if (m.kind !== 'text') content.className += ' placeholder';
    content.append(m.kind === 'text' ? m.text : '〔' + kinds[m.kind] + ' · 請在桌面查看〕');
  }
  const meta = document.createElement('span');
  meta.className = 'message-meta';
  if (m.incomplete) meta.textContent = '未完成 · ';
  meta.append(messageTime(m) || '時間未知');
  content.append(meta);
  return row;
}
// Compare adjacent rendered rows so loading an older page also joins its boundary.
function groupMessage(previous, row) {
  if (!previous || !row || previous.classList[0] !== row.classList[0] ||
      previous.classList.contains('incomplete') || row.classList.contains('incomplete')) return;
  const before = previous.querySelector('time'), time = row.querySelector('time');
  if (!before || !time) return;
  const start = new Date(before.dateTime), end = new Date(time.dateTime);
  if (end >= start && end - start <= 5 * 60 * 1000 && start.toDateString() === end.toDateString()) {
    row.classList.add('continued');
    row.replaceChildren(row.lastElementChild);
  }
}
function nearBottom(view = $('scroll'), height = view.clientHeight) {
  return view.scrollHeight - height - view.scrollTop <= 48;
}
function bottom() {
  const view = $('scroll');
  view.scrollTop = Math.max(0, view.scrollHeight - view.clientHeight);
  $('bottom').hidden = true;
}
let synced;
function updateTimes() {
  if (synced) $('synced').textContent = '紀錄更新 ' + stamp(synced);
  for (const time of document.querySelectorAll('#history time')) {
    time.textContent = stamp(new Date(time.dateTime));
  }
}
function closeSearch() {
  if ($('finder').open) $('finder').close();
  $('query').value = $('searchStatus').textContent = '';
  $('results').replaceChildren();
}
$('search').onclick = () => {
  $('searchStatus').textContent = '只搜尋手機可顯示的文字訊息。';
  $('finder').showModal();
};
$('closeSearch').onclick = closeSearch;
$('query').oninput = () => {
  $('results').replaceChildren();
  $('searchStatus').textContent = '';
};
$('finder').oncancel = e => {
  e.preventDefault();
  if (!working) closeSearch();
};
$('searchForm').onsubmit = e => {
  e.preventDefault();
  const query = $('query').value.trim();
  $('results').replaceChildren();
  if (!query) { $('searchStatus').textContent = '請輸入關鍵字。'; return; }
  return action(async () => {
    $('searchStatus').textContent = '搜尋中…';
    const {results,limited} = await api('search',{room,query});
    $('searchStatus').textContent = limited ? '只顯示最新 24 筆，點選可查看前後訊息。' :
      results.length ? '找到 ' + results.length + ' 筆，點選可查看前後訊息。' : '找不到相符的訊息。';
    for (const hit of results) {
      const button = document.createElement('button');
      button.append(messageLabel(hit),hit.snippet);
      button.onclick = () => action(async () => {
        closeSearch();
        try { await historyPage(hit.cursor); }
        catch (e) {
          if (e.code === 'room') e.message = '無法定位這則訊息，請重新連線後再搜尋。';
          throw e;
        }
      });
      $('results').append(button);
    }
  });
};
async function historyPage(cursor = '', force = false) {
  const page = await api('history',{room,cursor});
  const list = $('history'), view = $('scroll');
  // Replacing a paginated transcript would discard the reader's anchor.
  if (!cursor && !force && list.children.length && !nearBottom(view)) {
    deferred = true;
    $('bottom').hidden = false;
    $('bottom').textContent = '更新並回到底部 ↓';
    return;
  }
  const height = view.scrollHeight, top = view.scrollTop;
  next = page.next;
  $('older').hidden = !next;
  const rows = page.messages.map(bubble);
  for (let i = 1; i < rows.length; i++) groupMessage(rows[i-1],rows[i]);
  if (Number.isInteger(page.focus)) {
    list.replaceChildren(...rows);
    deferred = true;
    synced = null;
    $('synced').textContent = '搜尋定位 · 顯示命中訊息附近的紀錄';
    $('bottom').hidden = false;
    $('bottom').textContent = '回到最新訊息 ↓';
    const target = rows[page.focus];
    target.classList.add('match');
    target.tabIndex = -1;
    target.focus({preventScroll:true});
    target.scrollIntoView({block:'center'});
    return;
  }
  if (cursor) {
    groupMessage(rows[rows.length-1],list.children[0]);
    list.prepend(...rows);
  } else list.replaceChildren(...(rows.length ? rows : ['還沒有訊息']));
  if (cursor) view.scrollTop = top + view.scrollHeight - height;
  else {
    deferred = false;
    $('bottom').textContent = '回到底部 ↓';
    synced = new Date();
    updateTimes();
    bottom();
  }
}
async function enterRoom(r, preserve = false) {
  page = detail = '';
  clearPanel('');
  if (!r) return connect();
  await select(r,preserve);
  if (navigator.onLine) await snapshot();
}
function showRooms() {
  $('rooms').replaceChildren(...rooms.map(r => {
    const button = document.createElement('button');
    button.textContent = (r.main ? '固定 · ' : '') + r.name + (drafts[r.id]?.value ? '　草稿' : '');
    button.setAttribute('aria-current',String(!page && room === r.id));
    button.onclick = () => action(() => enterRoom(r));
    button.disabled = working;
    return button;
  }));
}
async function select(r, preserve = false) {
  closeSearch();
  room = r.id;
  if (!preserve) {
    next = synced = null;
    deferred = false;
    $('bottom').hidden = true;
    $('synced').textContent = '';
    $('history').replaceChildren();
  }
  $('title').textContent = r.name;
  const draft = drafts[room]?.value || '';
  if ($('message').value !== draft) $('message').value = draft;
  showRooms();
  layout(false);
  save();
  if (!preserve) $('scroll').focus();
  grow();
  if (navigator.onLine) await historyPage();
  else state('離線 · 草稿保留在本機','down');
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
      state('正在核對候選…');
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
        state(token ? '無法更新' : '請重新配對','down');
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
function requestKey() {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)),
    n => n.toString(16).padStart(2,'0')).join('');
}
function closeEditor() {
  if ($('editor').open) $('editor').close();
  $('roomForm').onsubmit = null;
  $('roomName').value = $('editTitle').textContent = $('editError').textContent = '';
}
$('cancelEdit').onclick = closeEditor;
$('editor').oncancel = e => working ? e.preventDefault() : closeEditor();
const verbs = {create:'新增副聊天室',rename:'改名',archive:'封存',restore:'取消封存'};
function editRoom(action,r) {
  if (working || page !== 'manage' || r?.main || (!r && action !== 'create')) return;
  const rename = action === 'rename';
  $('editTitle').textContent = verbs[action] + (r ? ' · ' + r.name + ' · ' + r.id.slice(0,8) : '');
  $('editHint').textContent = action === 'create' ? '建立空白副室後，可在管理清單改名。' :
    rename ? '可與其他聊天室同名，首尾空白會移除。' :
    r.archived ? '取消封存後，可從選單開啟並傳送訊息。' : '封存後無法傳送訊息，草稿會保留。';
  $('nameLabel').hidden = !rename;
  $('roomName').value = rename ? r.name : '';
  $('saveRoom').textContent = verbs[action];
  const pending = {};
  $('roomForm').onsubmit = event => {
    event.preventDefault();
    const name = rename ? $('roomName').value : '';
    if (rename && (!name.trim() || name.length > 128)) {
      $('editError').textContent = '請輸入 1 至 128 字元的名稱，不可全為空白。';
      return;
    }
    if (!navigator.onLine) { $('editError').textContent = '離線 · 未送出，請連線後再試。'; return; }
    if (working) return;
    if (!pending.key || pending.name !== name) {
      pending.key = requestKey();
      pending.name = name;
    }
    return submitRoom({action,room:r?.id || '',name},pending);
  };
  $('editor').showModal();
  if (rename) $('roomName').focus();
}
function submitRoom(data,pending) {
  return action(async () => {
    $('editError').textContent = '處理中…';
    let result;
    try { result = await api('manage',data,pending.key); }
    catch (e) {
      if (!token) throw e;
      if (['busy','offline','invalid'].includes(e.code)) pending.key = null;
      $('editError').textContent = e.code === 'unavailable' ? '桌面無法完成要求，請關閉視窗並重新整理核對。' :
        e.code ? e.message : '連線中斷，結果未確認。請重新整理核對，或沿用原請求重試。';
      return;
    }
    closeEditor();
    const done = verbs[data.action] + '完成 · 副室 ' + result.id.slice(0,8);
    try { await openPage('manage'); $('notice').textContent = done; }
    catch (e) {
      if (!token) throw e;
      unavailable(e);
      $('notice').textContent = done + '，清單更新失敗，請重新整理。';
    }
  });
}
$('createRoom').onclick = () => editRoom('create');
function roomCard(r) {
  const row = card(r.name);
  if (r.main) { row.append('主聊天室固定，不可改名或封存。'); return; }
  row.append((r.archived ? '已封存 · 無法傳送訊息' : '副室') + ' · ' + r.id.slice(0,8));
  const choices = document.createElement('div');
  choices.className = 'choices';
  for (const verb of ['rename',r.archived ? 'restore' : 'archive']) {
    const button = document.createElement('button');
    button.textContent = verbs[verb];
    button.onclick = () => editRoom(verb,r);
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
  $('heading').textContent = {manage:'管理聊天室',candidates:'記憶候選',system:'系統狀態',
    tasks:detail ? '任務詳情' : '目前任務'}[page];
  $('panel').scrollTop = 0;
  $('heading').focus();
  clearPanel('載入中…');
  state('連線中…');
  if (!navigator.onLine) { state('離線','down'); clearPanel('離線 · 無法更新'); return; }
  const data = await (page === 'system' ? api('status') : detail ? api('task',{id}) : api(page));
  if (!navigator.onLine) { clearPanel('離線 · 無法更新'); return; }
  disconnected = false;
  const mode = page === 'manage' ? '管理聊天室' : page === 'candidates' ? '逐筆確認' : '唯讀';
  state('已連線 · ' + new Date().toLocaleString('zh-TW',{hour12:false}) + ' 快照 · ' + mode,'ok');
  if (page === 'manage') {
    rooms = data.active;
    showRooms();
    $('hint').textContent = '封存後無法傳送訊息。永久刪除僅限桌面操作。';
    data.rooms.forEach(roomCard);
  } else if (page === 'candidates') {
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
for (const name of pages) $(name).onclick = () => action(() => openPage(name));
async function connect() {
  if (page) return openPage(page,detail);
  ready = false;
  layout(false);
  if (!navigator.onLine || !token) {
    state(navigator.onLine ? '尚未配對' : '離線 · 請重新連線','down');
    return;
  }
  state(disconnected ? '斷線 · 重連中…' : '連線中…');
  $('taskSummary').textContent = '任務待更新';
  rooms = (await api('rooms')).rooms;
  const original = rooms.find(r => r.id === room);
  if (room && !original) $('notice').textContent = '原聊天室已不可用。';
  if (rooms.length) await select(original || rooms[0],!!original);
  else {
    room = '';
    showRooms();
    $('history').replaceChildren();
    $('message').value = '';
    layout(false);
    $('notice').textContent = '沒有可用的聊天室。';
  }
  await snapshot();
}
function state(message,level = '') {
  $('state').setAttribute('data-level',level);
  $('state').textContent = message;
}
function unavailable(error) {
  ready = false;
  disconnected = !!token && (!error?.code || ['unavailable','offline'].includes(error.code));
  $('taskSummary').textContent = '任務待更新';
  state(!navigator.onLine ? '離線' : !token ? '尚未配對' : disconnected ?
    '斷線 · ' + (page ? '請重新整理' : '將自動重連') : '請重新連線','down');
}
function taskSummary(data) {
  if (!data) return '任務讀取失敗';
  const counts = new Map();
  for (const t of data.tasks) counts.set(t.status,(counts.get(t.status) || 0)+1);
  const partial = data.limited || data.unavailable;
  if (!counts.size) return partial ? '任務待核對' : '無綁定任務';
  const first = [...counts].sort(([a],[b]) => Number(a === '完成') - Number(b === '完成'))[0];
  return '任務 · ' + first[0] + ' ' + first[1] + (counts.size > 1 || partial ? ' 等' : '');
}
async function snapshot(controller = request) {
  const status = await api('status',undefined,undefined,controller);
  const checked = new Date();
  let summary;
  try { summary = await api('tasks',undefined,undefined,controller); }
  catch (e) {
    if (!token || !e.code || e.code === 'unavailable') throw e;
  }
  controller.signal.throwIfAborted();
  disconnected = false;
  $('taskSummary').textContent = taskSummary(summary);
  ready = status.online && status.ready && !status.busy;
  const mode = !status.online ? '桌面離線' : status.busy ? '忙線中' : ready ? '閒置' : '尚未就緒';
  state('已連線 · ' + mode + ' · ' + status.model + ' · ' + stamp(checked),ready ? 'ok' : '');
}
// Read-only probes never replay a send or a decision, or lock the editor.
async function poll() {
  updateTimes();
  if (document.hidden || !token || page || working || probe || !navigator.onLine) return;
  if (disconnected) return action(connect);
  const controller = probe = new AbortController();
  try { await snapshot(controller); }
  catch (e) {
    if (probe !== controller) return;
    unavailable(e);
    if (!token) $('notice').textContent = errors.unauthorized;
  } finally {
    if (probe === controller) {
      probe = null;
      controls();
    }
  }
}
setInterval(poll,15000);
document.addEventListener('visibilitychange',() => {
  if (!document.hidden && token && !page && !working && navigator.onLine) {
    ready = false;
    controls();
    state('連線中…');
    return poll();
  }
});
$('chatTab').onclick = () => {
  if (!page) return;
  const original = rooms.find(r => r.id === room);
  return action(() => enterRoom(original || rooms[0],!!original));
};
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
$('bottom').onclick = () => deferred ? action(() => historyPage('',true)) : bottom();
// A wrapped status or delivery notice can shrink the thread after history renders.
if (window.ResizeObserver) {
  let previousHeight = 0;
  new window.ResizeObserver(() => {
    const view = $('scroll'), height = view.clientHeight;
    if (height && height < previousHeight && !deferred && nearBottom(view,previousHeight)) bottom();
    previousHeight = height;
  }).observe($('scroll'));
}
$('scroll').onscroll = () => {
  $('bottom').hidden = !deferred && nearBottom();
  if (!page && $('scroll').scrollTop <= 1 && navigator.onLine) $('older').onclick();
};
function grow() {
  const input = $('message'), follow = nearBottom();
  input.style.height = 'auto';
  input.style.height = (input.scrollHeight + input.offsetHeight - input.clientHeight) + 'px';
  if (follow && !deferred) bottom();
}
function viewport() {
  const visual = window.visualViewport;
  if (visual?.scale > 1) return;
  const height = visual?.height || window.innerHeight;
  const follow = nearBottom();
  document.body.style.setProperty('--screen',height + 'px');
  document.body.style.setProperty('--offset',(visual?.offsetTop || 0) + 'px');
  document.body.classList.toggle('compact',height < 420);
  document.body.classList.toggle('short',height < 280);
  if (follow && !deferred) bottom();
}
window.visualViewport?.addEventListener('resize',viewport);
window.visualViewport?.addEventListener('scroll',viewport);
window.addEventListener('resize',viewport);
viewport();
$('message').oninput = () => {
  grow();
  const value = $('message').value;
  if (!value) delete drafts[room];
  else if (value.trim() !== drafts[room]?.value.trim()) drafts[room] = {value};
  else drafts[room].value = value;
  save();
  showRooms();
  controls();
};
$('message').onkeydown = e => {
  if (!e.isComposing && e.keyCode !== 229 && e.key === 'Enter' && (e.ctrlKey || e.metaKey)) {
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
    if (!pending.key) pending.key = requestKey();
    drafts[room] = pending;
    save();
    sending = true;
    controls();
    $('taskSummary').textContent = '任務待更新';
    state('送出中 · 等待 Sunday 回覆…');
    try {
      await api('messages',{room,text},pending.key);
    } catch (e) {
      // These rejections precede generation. A rejected Lazy turn stays rejected for that key.
      if (['busy','offline','invalid','limit','room'].includes(e.code)) {
        drafts[room] = {value};
        save();
      }
      throw e;
    }
    delete drafts[room];
    $('message').value = '';
    sending = false;
    controls();
    grow();
    save();
    showRooms();
    state('已連線 · 已收到回覆','ok');
    try { await historyPage(); await snapshot(); }
    catch (e) {
      if (!token) throw e;
      unavailable(e);
      $('notice').textContent = '已收到回覆 · 更新失敗，請重新連線';
    }
  });
};
window.addEventListener('offline', () => {
  closeSearch();
  if ($('review').open) {
    dismiss();
    $('notice').textContent = '離線 · 未送出，候選仍待確認。';
  } else if (page === 'candidates') $('notice').textContent = '離線 · 無法審核，回線後會重新核對清單。';
  if (page === 'manage') $('notice').textContent = '離線 · 清單尚未更新。';
  else if (page) clearPanel('離線 · 無法更新');
  probe?.abort();
  probe = null;
  request?.abort();
  unavailable();
  controls();
});
window.addEventListener('online', () => {
  if (working) reconnect = true;
  else return action(connect);
});
if ('serviceWorker' in navigator) {
  const worker = navigator.serviceWorker, update = $('updateShell');
  let controlled = !!worker.controller, reloading = false;
  worker.addEventListener('controllerchange', () => {
    if (controlled) update.hidden = false;
    controlled = true;
  });
  update.onclick = () => {
    if (reloading) return;
    if (working || sending || $('review').open) {
      $('notice').textContent = '請等操作完成後再更新。';
      return;
    }
    if ($('message').value || Object.keys(drafts).length) {
      $('notice').textContent = '聊天室仍有草稿，請先送出或清空再更新。';
      return;
    }
    reloading = true;
    window.location.reload();
  };
  worker.register('/sw.js',{updateViaCache:'none'}).then(registration => {
    const check = () => {
      if (!document.hidden && navigator.onLine) registration.update().catch(() => {});
    };
    document.addEventListener('visibilitychange',check);
    window.addEventListener('focus',check);
    setInterval(check, 60 * 60 * 1000);
  }).catch(() => {
    $('notice').textContent = '離線外殼無法使用。';
  });
}
action(connect);
