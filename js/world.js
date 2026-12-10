/* איזה עולם לטעון: ברירת המחדל היא הרחבה הפתוחה (הגרסה הקיימת).
 * ?world=galleria (או window.SY_WORLD = 'galleria') טוען את גרסת הפיתוח: קניון מקורה עם גג זכוכית. */
(function () {
  'use strict';
  const galleria = /[?&]world=galleria\b/.test(location.search) || window.SY_WORLD === 'galleria';
  window.StoreWorld = { galleria };
  if (galleria) document.documentElement.classList.add('world-galleria');

  // גרירה לסיבוב המבט (בעיקר בטלפון) אינה "לחיצה": אם האצבע/העכבר זזו, לא פותחים מוצר או חלון.
  // רץ בשלב ה-capture, לפני רכיב ה-cursor של A-Frame, ומבטל את הלחיצה שלו.
  let down = null;
  const pt = (e) => (e.changedTouches && e.changedTouches[0]) || e;
  window.addEventListener('pointerdown', (e) => { down = { x: e.clientX, y: e.clientY }; }, true);
  window.addEventListener('touchstart', (e) => { const p = pt(e); down = { x: p.clientX, y: p.clientY }; }, true);
  const up = (e) => {
    if (!down || !e.target || e.target.tagName !== 'CANVAS') return;
    const p = pt(e);
    if (Math.hypot(p.clientX - down.x, p.clientY - down.y) > 12) {
      const sc = document.querySelector('a-scene'), c = sc && sc.components && sc.components.cursor;
      if (c) c.cursorDownEl = null; // A-Frame פולט click רק כשהלחיצה התחילה והסתיימה על אותו אובייקט
    }
  };
  ['mouseup', 'touchend', 'pointerup'].forEach((t) => window.addEventListener(t, up, true));
})();
