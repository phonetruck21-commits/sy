/* רדיו בקניון: תחנות רדיו ישראליות בשידור חי.
   כתובות השידור נמשכות בזמן אמת ממאגר התחנות הפתוח radio-browser (כתובות משתנות מדי פעם),
   ותחנה עם url קבוע משתמשת בו ישירות. אפשר להחליף/להוסיף תחנות דרך window.SY_STATIONS. */
(function () {
  'use strict';
  const STATIONS = window.SY_STATIONS || [
    { id: 'glz', name: 'גלגלצ', tag: 'להיטים', q: ['Galgalatz', 'גלגלצ'] },
    { id: 'galatz', name: 'גלי צה"ל', tag: 'חדשות ותוכן', q: ['Galei Tzahal', 'גלי צה"ל', 'Galatz'] },
    { id: 'kan88', name: 'כאן 88', tag: 'מוזיקה איכותית', q: ['Kan 88', 'כאן 88'] },
    { id: 'kangimel', name: 'כאן גימל', tag: 'מוזיקה ישראלית', q: ['Kan Gimel', 'כאן גימל'] },
    { id: 'kanbet', name: 'כאן ב', tag: 'חדשות', q: ['Kan Bet', 'כאן ב'] },
    { id: 'eco99', name: 'eco99fm', tag: 'פופ', q: ['eco99', 'Eco 99'] },
    { id: '103', name: '103FM', tag: 'דיבור ומוזיקה', q: ['103FM', '103 FM'] },
    { id: '102', name: 'רדיו תל אביב 102FM', tag: 'מוזיקה', q: ['102FM', 'Radio Tel Aviv'] },
    { id: '100', name: 'רדיו 100FM', tag: 'להיטים', q: ['100FM', 'Radio 100'] },
  ];
  const API = ['de1', 'fi1', 'nl1', 'at1'].map((h) => 'https://' + h + '.api.radio-browser.info');
  const KEY = 'sy-radio';
  const $ = (s) => document.querySelector(s);
  const h = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text !== undefined) e.textContent = text; return e; };
  const store = (() => { try { return JSON.parse(localStorage.getItem(KEY)) || {}; } catch (e) { return {}; } })();
  const save = () => { try { localStorage.setItem(KEY, JSON.stringify(store)); } catch (e) { /* ignore */ } };

  const audio = new Audio();
  audio.preload = 'none';
  audio.volume = typeof store.vol === 'number' ? store.vol : 0.7;
  let current = null, hls = null, ambWasOn = false, status = '';
  const cache = {};

  async function api(path) {
    for (const base of API) {
      try {
        const r = await fetch(base + path, { headers: { Accept: 'application/json' } });
        if (r.ok) return await r.json();
      } catch (e) { /* ננסה שרת אחר */ }
    }
    return [];
  }
  async function resolve(st) {
    if (st.url) return { url: st.url, hls: /\.m3u8/.test(st.url) };
    if (cache[st.id]) return cache[st.id];
    for (const q of st.q || [st.name]) {
      const list = await api('/json/stations/search?countrycode=IL&hidebroken=true&order=clickcount&reverse=true&limit=8&name=' + encodeURIComponent(q));
      const ok = list.filter((s) => s.lastcheckok === 1 && /^https:/.test(s.url_resolved || ''));
      if (ok.length) { const s = ok[0]; return (cache[st.id] = { url: s.url_resolved, hls: s.hls === 1 || /\.m3u8/.test(s.url_resolved), uuid: s.stationuuid }); }
    }
    return null;
  }
  function loadHls() {
    if (window.Hls) return Promise.resolve(window.Hls);
    return new Promise((ok, no) => {
      const s = document.createElement('script');
      s.src = 'https://cdnjs.cloudflare.com/ajax/libs/hls.js/1.5.13/hls.min.js';
      s.onload = () => ok(window.Hls); s.onerror = no; document.head.appendChild(s);
    });
  }
  function ambience(off) {
    const A = window.StoreFX && window.StoreFX.Ambience;
    if (!A) return;
    if (off && A.on) { ambWasOn = true; A.toggle(); }
    else if (!off && ambWasOn) { ambWasOn = false; if (!A.on) A.toggle(); }
  }
  function stopMedia() {
    if (hls) { hls.destroy(); hls = null; }
    audio.pause(); audio.removeAttribute('src'); audio.load();
  }
  async function play(st) {
    stopMedia();
    current = st; status = 'מתחבר…'; render();
    try {
      const src = await resolve(st);
      if (current !== st) return;
      if (!src) throw new Error('none');
      if (src.hls && !audio.canPlayType('application/vnd.apple.mpegurl')) {
        const Hls = await loadHls();
        if (current !== st) return;
        hls = new Hls(); hls.loadSource(src.url); hls.attachMedia(audio);
      } else audio.src = src.url;
      await audio.play();
      status = 'בשידור חי'; store.last = st.id; save(); ambience(true);
      if (src.uuid) api('/json/url/' + src.uuid); // סופר האזנה במאגר, כמקובל
    } catch (e) {
      if (current !== st) return;
      status = 'התחנה לא זמינה כרגע – נסו תחנה אחרת'; current = null; stopMedia(); ambience(false);
    }
    render();
  }
  function stop() { current = null; status = ''; stopMedia(); ambience(false); render(); }
  audio.addEventListener('waiting', () => { if (current) { status = 'טוען…'; render(); } });
  audio.addEventListener('playing', () => { if (current) { status = 'בשידור חי'; render(); } });

  /* ---------- ממשק ---------- */
  let panel, btn;
  function render() {
    if (!panel) return;
    panel.querySelectorAll('.rd-st').forEach((b) => {
      const on = current && b.dataset.id === current.id;
      b.setAttribute('aria-pressed', on ? 'true' : 'false');
    });
    panel.querySelector('.rd-now').textContent = current ? current.name + ' · ' + status : (status || 'בחרו תחנה להאזנה');
    panel.querySelector('.rd-stop').disabled = !current;
    btn.classList.toggle('on', !!current);
    btn.setAttribute('aria-label', current ? 'רדיו: מנגן ' + current.name : 'רדיו – תחנות');
  }
  function open() { panel.hidden = false; btn.setAttribute('aria-expanded', 'true'); const f = panel.querySelector('[aria-pressed="true"]') || panel.querySelector('.rd-st'); if (f) f.focus(); }
  function close() { panel.hidden = true; btn.setAttribute('aria-expanded', 'false'); btn.focus(); }
  function build() {
    const acts = $('.hud-actions');
    if (!acts) return;
    btn = h('button', null); btn.id = 'hud-radio'; btn.type = 'button';
    btn.setAttribute('aria-controls', 'radio-panel'); btn.setAttribute('aria-expanded', 'false');
    btn.innerHTML = '<span aria-hidden="true">📻</span><span class="rd-lbl">רדיו</span>';
    const snd = $('#hud-sound'); acts.insertBefore(btn, snd ? snd.nextSibling : null);

    panel = h('section'); panel.id = 'radio-panel'; panel.hidden = true;
    panel.setAttribute('role', 'dialog'); panel.setAttribute('aria-labelledby', 'rd-title');
    const head = h('div', 'rd-head');
    const t = h('h2', null, '📻 רדיו בקניון'); t.id = 'rd-title';
    const x = h('button', 'rd-x', '✕'); x.type = 'button'; x.setAttribute('aria-label', 'סגירת הרדיו'); x.onclick = close;
    head.append(t, x);
    const now = h('p', 'rd-now'); now.setAttribute('aria-live', 'polite');
    const list = h('ul', 'rd-list');
    STATIONS.forEach((st) => {
      const li = h('li'), b = h('button', 'rd-st'); b.type = 'button'; b.dataset.id = st.id;
      b.append(h('b', null, st.name), h('span', null, st.tag || ''));
      b.onclick = () => (current && current.id === st.id ? stop() : play(st));
      li.append(b); list.append(li);
    });
    const ctl = h('div', 'rd-ctl');
    const s = h('button', 'rd-stop', '■ עצירה'); s.type = 'button'; s.onclick = stop;
    const vl = h('label', 'rd-vol'); vl.append(h('span', null, 'עוצמה'));
    const v = h('input'); v.type = 'range'; v.min = 0; v.max = 1; v.step = 0.05; v.value = audio.volume;
    v.oninput = () => { audio.volume = +v.value; store.vol = audio.volume; save(); };
    vl.append(v); ctl.append(s, vl);
    const foot = h('p', 'rd-foot', 'שידור חי מהתחנות עצמן. הרדיו מנגן רק כשבוחרים תחנה.');
    panel.append(head, now, list, ctl, foot);
    document.body.append(panel);
    btn.onclick = () => (panel.hidden ? open() : close());
    panel.addEventListener('keydown', (e) => { if (e.key === 'Escape') { e.stopPropagation(); close(); } });
    render();
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', build); else build();
  window.StoreRadio = { STATIONS, play: (id) => { const st = STATIONS.find((s) => s.id === id); if (st) play(st); }, stop, get current() { return current; }, audio };
})();
