/* נגישות – S.Y Phone Truck / S.Y Mall
 * 1. תפריט נגישות (כפתור ♿ קבוע): הגדלת טקסט, ניגודיות גבוהה, עצירת תנועה, הקראה בקול, הדגשת מיקוד
 * 2. "קנייה נגישה" – כל המוצרים של המשאית ושל חנויות המתחם ברשימה פשוטה, בלי תלת-ממד:
 *    עובדת עם קורא מסך, מקלדת בלבד, מתג, הגדלה וזיהוי קולי. מוסיפים לסל ומשלמים כרגיל.
 * 3. קישור להצהרת הנגישות (accessibility.html)
 * ההגדרות נשמרות בדפדפן.
 */
(function () {
  'use strict';
  const $ = (s) => document.querySelector(s);
  const h = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text !== undefined) e.textContent = text; return e; };
  const V = () => window.VRStore;
  const KEY = 'sy-a11y-v1';
  const prefs = (() => { try { return { text: 1, contrast: false, still: false, speak: false, focus: false, ...JSON.parse(localStorage.getItem(KEY)) }; } catch (e) { return { text: 1, contrast: false, still: false, speak: false, focus: false }; } })();
  const save = () => { try { localStorage.setItem(KEY, JSON.stringify(prefs)); } catch (e) { /* ignore */ } };
  const fmt = (n) => `${Number(n).toLocaleString('he-IL')} ₪`;

  /* ---------- הקראה בקול ---------- */
  function say(text, force) {
    if (!(prefs.speak || force) || !('speechSynthesis' in window)) return;
    const u = new SpeechSynthesisUtterance(String(text).replace(/[^\p{L}\p{N}\s.,!?'"%₪:-]/gu, ' '));
    u.lang = 'he-IL'; u.rate = 0.95;
    speechSynthesis.cancel(); speechSynthesis.speak(u);
  }
  // הודעה לקורא מסך (וגם בקול כשההקראה פועלת)
  function announce(text) {
    const live = $('#a11y-live');
    if (live) { live.textContent = ''; setTimeout(() => { live.textContent = text; }, 30); }
    say(text);
  }

  /* ---------- החלת ההגדרות ---------- */
  function apply() {
    const b = document.body;
    b.classList.toggle('a11y-contrast', prefs.contrast);
    b.classList.toggle('a11y-still', prefs.still);
    b.classList.toggle('a11y-focus', prefs.focus);
    b.style.setProperty('--a11y-zoom', prefs.text);
    b.classList.toggle('a11y-zoom', prefs.text > 1);
    // עצירת תנועה: בלי מעברי מצלמה ארוכים ובלי אפקטים
    const post = document.querySelector('a-scene') && document.querySelector('a-scene').components && document.querySelector('a-scene').components.cinematic;
    if (post) post.data.bloom = prefs.still || prefs.contrast ? 0 : 0.55;
    renderMenu();
  }

  /* ---------- תפריט נגישות ---------- */
  function renderMenu() {
    const box = $('#a11y-menu .a11y-opts');
    if (!box) return;
    box.innerHTML = '';
    const toggle = (key, label, desc) => {
      const b = h('button', 'a11y-opt'); b.type = 'button';
      b.setAttribute('aria-pressed', String(!!prefs[key]));
      b.append(h('b', null, label), h('span', null, desc));
      b.addEventListener('click', () => { prefs[key] = !prefs[key]; save(); apply(); announce(`${label}: ${prefs[key] ? 'פועל' : 'כבוי'}`); box.querySelector(`[data-k="${key}"]`).focus(); });
      b.dataset.k = key;
      box.append(b);
    };
    const size = h('div', 'a11y-size');
    size.append(h('b', null, 'גודל טקסט'));
    [[1, 'רגיל'], [1.25, 'גדול'], [1.5, 'גדול מאוד']].forEach(([v, l]) => {
      const b = h('button', null, l); b.type = 'button';
      b.setAttribute('aria-pressed', String(prefs.text === v));
      b.addEventListener('click', () => { prefs.text = v; save(); apply(); announce(`גודל טקסט: ${l}`); });
      size.append(b);
    });
    box.append(size);
    toggle('contrast', 'ניגודיות גבוהה', 'רקע שחור, טקסט לבן וצהוב');
    toggle('still', 'עצירת תנועה', 'מעברים מיידיים, בלי אנימציות והבהובים');
    toggle('speak', 'הקראה בקול', 'מקריא מוצרים, מחירים והודעות');
    toggle('focus', 'הדגשת מיקוד', 'מסגרת צהובה עבה סביב מה שנבחר במקלדת');
  }
  function openMenu() {
    const m = $('#a11y-menu');
    m.hidden = false;
    renderMenu();
    m.querySelector('button').focus();
  }
  function closeMenu() { $('#a11y-menu').hidden = true; $('#a11y-btn').focus(); }

  /* ---------- קנייה נגישה ---------- */
  const Easy = {
    tab: 'truck', q: '',
    open() {
      const el = $('#easy-shop');
      el.hidden = false;
      document.body.classList.add('easy-open');
      $('#intro').hidden = true;
      this.render();
      el.querySelector('h1').focus();
      announce('קנייה נגישה. כל המוצרים ברשימה אחת. אפשר לחפש, לבחור קטגוריה ולהוסיף לסל.');
    },
    close() {
      $('#easy-shop').hidden = true;
      document.body.classList.remove('easy-open');
      // אם עוד לא נכנסו לחנות – חוזרים למסך הכניסה
      if (!document.body.classList.contains('in-store')) $('#intro').hidden = false;
    },
    groups() {
      const P = window.PRODUCTS || [];
      const cats = window.CATEGORIES || [];
      const truck = { id: 'truck', name: 'משאית S.Y – טלפונים ואביזרים', items: P.filter((p) => !p.mall) };
      const data = window.StoreMall && window.StoreMall.Mall.data;
      const stores = data ? data.slots.filter((s) => s.store).map((s) => ({ id: s.store.id, name: s.store.name, tagline: s.store.tagline, demo: s.store.demo, items: P.filter((p) => p.storeId === s.store.id) })) : [];
      return { truck, stores, cats };
    },
    render() {
      const { truck, stores, cats } = this.groups();
      const tabs = $('#easy-tabs'); tabs.innerHTML = '';
      const all = [truck, ...stores];
      all.forEach((g) => {
        const b = h('button', null, g.name); b.type = 'button';
        b.setAttribute('aria-pressed', String(this.tab === g.id));
        b.addEventListener('click', () => { this.tab = g.id; this.render(); announce(g.name); $('#easy-list').focus(); });
        tabs.append(b);
      });
      if (!stores.length) tabs.append(h('span', 'easy-note', 'חנויות המתחם נטענות…'));
      const g = all.find((x) => x.id === this.tab) || truck;
      const q = this.q.trim();
      const items = g.items.filter((p) => !q || (p.name + ' ' + (p.description || '')).includes(q));
      const list = $('#easy-list'); list.innerHTML = '';
      $('#easy-count').textContent = `${items.length} מוצרים · ${g.name}`;
      if (g.demo) list.append(h('li', 'easy-note', 'זוהי חנות לדוגמה – המוצרים מוצגים להמחשה ואינם למכירה.'));
      items.forEach((p) => {
        const li = h('li', 'easy-item');
        const id = 'ep-' + p.id.replace(/[^\w-]/g, '_');
        const art = h('article'); art.setAttribute('aria-labelledby', id);
        const pic = h('div', 'easy-pic');
        const e = V() && V().Products[p.id];
        const src = (e && e.thumb) || p.image;
        if (src) { const im = h('img'); im.src = src; im.alt = ''; pic.append(im); } else pic.textContent = p.emoji || '🛍️';
        const info = h('div', 'easy-info');
        const title = h('h3', null, p.name); title.id = id;
        const catName = (cats.find((c) => c.id === p.category) || {}).name || p.store || '';
        info.append(title, h('p', 'easy-price', fmt(p.price)));
        if (catName) info.append(h('p', 'easy-cat', catName));
        if (p.description) info.append(h('p', 'easy-desc', p.description));
        const row = h('div', 'easy-row');
        let variant = p.variants && p.variants.length ? p.variants[0].id : null;
        if (p.variants && p.variants.length) {
          const lab = h('label'); lab.append(h('span', null, 'צבע'));
          const sel = h('select');
          p.variants.forEach((v) => sel.append(new Option(v.label, v.id)));
          sel.addEventListener('change', () => { variant = sel.value; });
          lab.append(sel); row.append(lab);
        }
        const ql = h('label'); ql.append(h('span', null, 'כמות'));
        const qty = h('input'); qty.type = 'number'; qty.min = 1; qty.max = 20; qty.value = 1; qty.inputMode = 'numeric';
        ql.append(qty); row.append(ql);
        const speakBtn = h('button', 'easy-btn ghost', 'הקראה'); speakBtn.type = 'button';
        speakBtn.setAttribute('aria-label', `הקראת ${p.name}`);
        speakBtn.addEventListener('click', () => say(`${p.name}. מחיר ${p.price} שקלים. ${p.description || ''}`, true));
        const add = h('button', 'easy-btn', p.demo ? 'לא למכירה' : 'הוספה לסל'); add.type = 'button';
        add.disabled = !!p.demo;
        add.setAttribute('aria-label', `הוספת ${p.name} לסל`);
        add.addEventListener('click', () => {
          const n = Math.max(1, Math.min(20, parseInt(qty.value, 10) || 1));
          V().Cart.add(p, variant, n);
          announce(`נוסף לסל: ${p.name}, כמות ${n}. בסל ${V().Cart.count()} פריטים, סך הכול ${fmt(V().Cart.grandTotal())}.`);
          this.updateCart();
        });
        row.append(add, speakBtn);
        info.append(row);
        art.append(pic, info); li.append(art); list.append(li);
      });
      if (!items.length) list.append(h('li', 'easy-note', 'לא נמצאו מוצרים. נסו מילה אחרת.'));
      this.updateCart();
    },
    updateCart() {
      const C = V() && V().Cart; if (!C) return;
      $('#easy-cart').textContent = C.count() ? `לסל ולתשלום · ${C.count()} פריטים · ${fmt(C.grandTotal())}` : 'הסל ריק';
      $('#easy-cart').disabled = !C.count();
    },
  };

  /* ---------- חיבור ---------- */
  function init() {
    // כפתור הנגישות הקבוע והתפריט
    $('#a11y-btn').addEventListener('click', () => ($('#a11y-menu').hidden ? openMenu() : closeMenu()));
    $('#a11y-menu .drawer-x').addEventListener('click', closeMenu);
    $('#a11y-easy').addEventListener('click', () => { closeMenu(); Easy.open(); });
    $('#intro-easy').addEventListener('click', () => {
      try { if (window.StoreSocial) window.StoreSocial.readProfile(false); } catch (e) { /* ignore */ }
      Easy.open();
    });
    $('#easy-close').addEventListener('click', () => Easy.close());
    $('#easy-search').addEventListener('input', (e) => { Easy.q = e.target.value; Easy.render(); });
    $('#easy-cart').addEventListener('click', () => { Easy.close(); V().CartDrawer.open(); });
    $('#easy-seller').addEventListener('click', () => { Easy.close(); if (window.StorePlay) window.StorePlay.Seller.open(); });
    $('#easy-3d').addEventListener('click', () => { Easy.close(); if (!document.body.classList.contains('in-store')) $('#intro-enter').click(); });
    document.addEventListener('keydown', (e) => {
      if (e.key !== 'Escape') return;
      if (!$('#a11y-menu').hidden) closeMenu();
      else if (!$('#easy-shop').hidden) Easy.close();
    });
    // קיצור מקלדת: Alt+A פותח את תפריט הנגישות
    document.addEventListener('keydown', (e) => { if (e.altKey && (e.key === 'a' || e.key === 'ש')) { e.preventDefault(); openMenu(); } });
    // עדכון הרשימה כשהסל או חנויות המתחם משתנים
    const hook = setInterval(() => {
      if (V() && V().Cart) { V().Cart.onChange(() => { if (!$('#easy-shop').hidden) Easy.updateCart(); }); clearInterval(hook); }
    }, 300);
    const mallHook = setInterval(() => {
      if (window.StoreMall && window.StoreMall.Mall.data) { clearInterval(mallHook); if (!$('#easy-shop').hidden) Easy.render(); }
    }, 500);
    // עצירת תנועה: מעברי מצלמה מהירים
    const navHook = setInterval(() => {
      const N = V() && V().Nav; if (!N) return; clearInterval(navHook);
      const go = N.go.bind(N);
      N.go = (id, opts = {}) => go(id, prefs.still ? { ...opts, speed: 60 } : opts);
    }, 300);
    // הקראת הודעות קופצות
    const toast = $('#dom-toast');
    if (toast) new MutationObserver(() => { if (toast.textContent) say(toast.textContent); }).observe(toast, { childList: true, characterData: true, subtree: true });
    if (window.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches && localStorage.getItem(KEY) === null) prefs.still = true;
    apply();
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init); else init();

  window.StoreA11y = { prefs, apply, Easy, say, announce, openMenu };
})();

/* מצב "להסתובב": מסתיר את כל הכפתורים והחלונות, משאיר ג'ויסטיק ומסך נקי */
(function () {
  'use strict';
  const $ = (s) => document.querySelector(s);
  function set(on) {
    document.body.classList.toggle('explore', on);
    $('#explore-toggle').setAttribute('aria-pressed', String(on));
    $('#explore-exit').hidden = !on;
    const hint = $('#explore-hint');
    hint.hidden = !on;
    if (on) {
      const V = window.VRStore;
      if (V) { V.Sheet && V.Sheet.close(); V.CartDrawer && V.CartDrawer.close(); V.Catalog && V.Catalog.close(); }
      if (window.StoreMall) { window.StoreMall.Sheet.close && window.StoreMall.Sheet.close(); }
      clearTimeout(set.t); set.t = setTimeout(() => { hint.hidden = true; }, 4000);
      $('#explore-exit').focus();
    } else $('#explore-toggle').focus();
  }
  function init() {
    $('#explore-toggle').addEventListener('click', () => set(!document.body.classList.contains('explore')));
    $('#explore-exit').addEventListener('click', () => set(false));
    document.addEventListener('keydown', (e) => { if (e.key === 'Escape' && document.body.classList.contains('explore')) set(false); });
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init); else init();
  window.StoreExplore = { set };
})();
