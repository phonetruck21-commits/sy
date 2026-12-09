/* איזה עולם לטעון: ברירת המחדל היא הרחבה הפתוחה (הגרסה הקיימת).
 * ?world=galleria (או window.SY_WORLD = 'galleria') טוען את גרסת הפיתוח: קניון מקורה עם גג זכוכית. */
(function () {
  'use strict';
  const galleria = /[?&]world=galleria\b/.test(location.search) || window.SY_WORLD === 'galleria';
  window.StoreWorld = { galleria };
  if (galleria) document.documentElement.classList.add('world-galleria');
})();
