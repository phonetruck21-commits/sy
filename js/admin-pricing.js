/* ניהול מחירים: תוספת גורפת, מחירי ספק, בדיקת תקינות ופרסום */
(function () {
  const $ = (s) => document.querySelector(s);
  const h = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; };
  const fmt = (n) => `${Number(n).toLocaleString('he-IL', { maximumFractionDigits: 2 })} ₪`;
  let token = '';
  try { token = sessionStorage.getItem('sy-admin') || ''; } catch (e) { /* */ }
  let data = null;

  async function api(url, body) {
    const r = await fetch(url, { method: body ? 'POST' : 'GET', headers: { Authorization: `Bearer ${token}`, ...(body ? { 'Content-Type': 'application/json' } : {}) }, body: body ? JSON.stringify(body) : undefined });
    const j = await r.json().catch(() => ({}));
    if (r.status === 401 || r.status === 503) throw Object.assign(new Error(j.error || 'אין גישה'), { auth: true });
    return { status: r.status, ...j };
  }

  const markup = () => Number($('#markup').value);
  function collect() {
    const costs = {};
    document.querySelectorAll('#rows input').forEach((i) => {
      if (i.value === '') return;
      const c = (costs[i.dataset.id] = costs[i.dataset.id] || {});
      if (i.dataset.v) (c.variants = c.variants || {})[i.dataset.v] = Number(i.value); else c.base = Number(i.value);
    });
    return costs;
  }
  function preview() {
    const m = markup();
    document.querySelectorAll('#rows tr').forEach((tr) => {
      const own = tr.querySelector('input');
      const base = document.querySelector(`#rows input[data-id="${own.dataset.id}"]:not([data-v])`);
      const v = own.value !== '' ? Number(own.value) : (own.dataset.v && base && base.value !== '' ? Number(base.value) : null);
      tr.querySelector('.sale').textContent = v != null && Number.isFinite(v) && Number.isFinite(m) ? fmt(Math.round((v + m) * 100) / 100) : '—';
    });
    $('#h-markup').textContent = Number.isFinite(m) ? m : '?';
  }
  function render() {
    $('#markup').value = data.markup;
    $('#pub-status').textContent = data.published ? `פורסם ${new Date(data.published.at).toLocaleString('he-IL')} · תוספת ${data.published.markup} ₪` : 'המנוע עוד לא פורסם – בחנות מוצגים המחירים הידניים מהקטלוג';
    $('#pub-status').className = data.published ? 'status' : 'status warn';
    const tb = $('#rows'); tb.innerHTML = '';
    const row = (label, id, vid, val, cls) => {
      const tr = h('tr', cls);
      const inp = h('input'); inp.type = 'number'; inp.min = '1'; inp.step = '0.01'; inp.inputMode = 'decimal'; inp.dir = 'ltr';
      inp.dataset.id = id; if (vid) inp.dataset.v = vid;
      inp.setAttribute('aria-label', `מחיר ספק – ${label}`);
      if (val != null) inp.value = val;
      if (vid) inp.placeholder = 'כמו המוצר';
      inp.addEventListener('input', preview);
      const td = h('td'); td.append(inp);
      tr.append(h('td', null, label), td, h('td', 'sale', '—'));
      tb.append(tr);
    };
    data.products.forEach((p) => {
      const c = data.costs[p.id] || {};
      row(p.name, p.id, null, c.base, 'product');
      p.variants.forEach((v) => row(v.label, p.id, v.id, c.variants && c.variants[v.id], 'variant'));
    });
    const hl = $('#history'); hl.innerHTML = '';
    (data.history || []).forEach((x) => hl.append(h('li', null, `${new Date(x.at).toLocaleString('he-IL')} · תוספת ${x.markup} ₪ · ${x.items} מחירים`)));
    if (!data.history || !data.history.length) hl.append(h('li', null, 'עוד אין פרסומים'));
    preview();
  }
  function report(rep, title) {
    const el = $('#report'); el.innerHTML = '';
    const box = h('div', `report ${rep.ok ? 'ok' : 'bad'}`);
    box.append(h('b', null, rep.ok ? `${title}: ${rep.count} מחירים תקינים` : `נמצאו ${rep.errors.length} בעיות – שום מחיר לא שונה`));
    if (!rep.ok) { const ul = h('ul'); rep.errors.forEach((e) => ul.append(h('li', null, e))); box.append(ul); }
    el.append(box);
  }
  async function load() {
    data = await api('/api/admin/pricing');
    $('#login').hidden = true; $('#app').hidden = false;
    render();
  }
  async function publish(onlyMarkup) {
    const body = onlyMarkup ? { markup: markup() } : { markup: markup(), costs: collect() };
    const rep = await api('/api/admin/pricing/publish', body);
    report(rep, 'פורסם');
    if (rep.ok) await load();
  }

  $('#login-form').addEventListener('submit', async (e) => {
    e.preventDefault();
    token = e.target.token.value.trim();
    try { await load(); try { sessionStorage.setItem('sy-admin', token); } catch (er) { /* */ } } catch (er) { $('#login-err').textContent = er.message; }
  });
  $('#markup').addEventListener('input', preview);
  $('#markup-save').addEventListener('click', () => publish(true));
  $('#publish').addEventListener('click', () => publish(false));
  $('#check').addEventListener('click', async () => report(await api('/api/admin/pricing/check', { markup: markup(), costs: collect() }), 'הבדיקה עברה'));
  $('#csv-load').addEventListener('click', async () => {
    const rep = await api('/api/admin/pricing/check', { markup: markup(), csv: $('#csv').value });
    document.querySelectorAll('#rows input').forEach((i) => {
      const c = rep.costs[i.dataset.id];
      const v = c && (i.dataset.v ? c.variants && c.variants[i.dataset.v] : c.base);
      if (v != null) i.value = v;
    });
    preview();
    report(rep, 'הרשימה נטענה ונבדקה');
  });
  if (token) load().catch(() => { token = ''; });
})();
