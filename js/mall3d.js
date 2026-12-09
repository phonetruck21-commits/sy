/* מתחם הקניות בתלת-ממד: רחוב שוק עם 8 בסטות של עסקים ברחבה, בדרך אל המשאית.
 * כל חנות: חזית זכוכית, שלט מואר בצבע המותג, ומוצרים בחלון הראווה שאפשר לקנות באותו סל.
 * מקום פנוי מציג "להשכרה" ומפנה לעמוד העסקים (merchant.html).
 * בלי שרת (תצוגה מקדימה) – מוצגות החנויות לדוגמה.
 */
(function () {
  'use strict';
  const V = () => window.VRStore;
  const $ = (s) => document.querySelector(s);
  const h = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text !== undefined) e.textContent = text; return e; };
  const FONT = '"Heebo", "Segoe UI", Arial, sans-serif';
  const fmt = (n) => `${Number(n).toLocaleString('he-IL')} ₪`;

  // רחוב השוק: שתי שורות של בסטות משני צדי מעבר (z≈8) שמוביל אל המשאית.
  // L = השורה הקרובה למשאית (פונה לרחבה), R = השורה הרחוקה (פונה למשאית). המרכז (x בין -5 ל-5) פתוח להליכה אל המשאית.
  const STALL_X = { 1: -11.2, 2: -7.6, 3: 7.6, 4: 11.2 };
  const ROW_Z = { L: 5.3, R: 10.9 };
  // קומה 1: אולם סגור ב-(0, 0, -60), שורה A פונה ל-+z ושורה B ל-‎-z
  const F1_X = { 1: -8, 2: -4.8, 3: -1.6, 4: 1.6, 5: 4.8, 6: 8 };
  const isF1 = (id) => id[0] === 'A' || id[0] === 'B';
  // הקניון המקורה (?world=galleria): הבסטות בשתי שורות לאורך השדרה, פונות אל המעבר.
  // F1–F3: עמדות הדגמה של חנות הדגל, מול המשאית
  const GAL = !!(window.StoreWorld && window.StoreWorld.galleria);
  const GZ = { 1: 12.2, 2: 15.6, 3: 19.0, 4: 22.4 };
  const GF = { F1: { x: -7, z: 4.8 }, F2: { x: 7, z: 4.8 }, F3: { x: -7, z: 8.2 } };
  const slotPose = (id) => {
    if (GAL && id[0] === 'F') { const f = GF[id]; return { x: f.x, z: f.z, ry: f.x < 0 ? Math.PI / 2 : -Math.PI / 2, side: 1, flagship: true }; }
    if (GAL && !isF1(id)) { const l = id[0] === 'L'; return { x: l ? -7 : 7, z: GZ[id[1]], ry: l ? Math.PI / 2 : -Math.PI / 2, side: 1 }; }
    if (isF1(id)) { const a = id[0] === 'A'; return { x: F1_X[id[1]], z: -60 + (a ? -3 : 3), ry: a ? 0 : Math.PI, side: a ? 1 : -1, floor: 1 }; }
    const near = id[0] === 'L';
    return { x: STALL_X[id[1]], z: ROW_Z[id[0]], ry: near ? 0 : Math.PI, side: near ? 1 : -1 };
  };
  const SLOT_IDS = ['L1', 'L2', 'L3', 'L4', 'R1', 'R2', 'R3', 'R4', 'A1', 'A2', 'A3', 'A4', 'A5', 'A6', 'B1', 'B2', 'B3', 'B4', 'B5', 'B6'];

  // אותו מידע כמו בשרת – לתצוגה בלי שרת
  const DEMO = {
    plans: [{ id: 'kiosk', name: 'דוכן', price: 149 }, { id: 'store', name: 'חנות', price: 349 }, { id: 'flagship', name: 'חנות דגל', price: 749 }],
    slots: SLOT_IDS.map((id) => ({ id, status: 'free' })),
  };
  [
    { id: 'demo-flowers', slot: 'L2', plan: 'store', name: 'פרחי השדרה', tagline: 'זרים טריים כל בוקר', color: '#e0457b', products: [['p1', 'זר ורדים אדומים', 189, 'זר של 15 ורדים אדומים עם עלוות אקליפטוס.', '🌹'], ['p2', 'זר פרחי שדה', 149, 'זר עונתי צבעוני, משלוח עד הבית.', '💐'], ['p3', 'עציץ סחלב', 129, 'סחלב לבן בכלי קרמיקה.', '🌸']] },
    { id: 'demo-coffee', slot: 'R2', plan: 'store', name: 'קלייה ברחבה', tagline: 'פולי קפה טריים', color: '#b7793f', products: [['p1', 'קפה אספרסו 500 גרם', 69, 'תערובת בית קלויה בינונית-כהה.', '☕'], ['p2', 'מקינטה 6 כוסות', 119, 'מקינטה אלומיניום קלאסית.', '🫖'], ['p3', 'מארז טעימות', 99, '4 זנים × 125 גרם.', '🎁']] },
    { id: 'demo-fashion', slot: 'A2', plan: 'store', name: 'סטייל אורבני', tagline: 'אופנת רחוב ואקססוריז', color: '#6c4cf0', products: [['p1', 'כובע מצחייה', 79, 'כובע כותנה מתכוונן.', '🧢'], ['p2', 'תיק צד', 149, 'תיק צד קומפקטי ועמיד במים.', '👜'], ['p3', 'משקפי שמש', 119, 'מסגרת קלה עם הגנת UV400.', '🕶️']] },
    { id: 'demo-home', slot: 'B4', plan: 'store', name: 'בית ונוי', tagline: 'עיצוב ומתנות לבית', color: '#2a9d8f', products: [['p1', 'נר ריחני', 59, 'נר סויה בניחוח וניל.', '🕯️'], ['p2', 'כרית נוי', 89, 'כרית פשתן 45×45.', '🛋️'], ['p3', 'עציץ קקטוס', 39, 'קקטוס קטן בכלי קרמיקה.', '🌵']] },
    { id: 'demo-toys', slot: 'L3', plan: 'kiosk', name: 'צעצועי עץ', tagline: 'משחקים שנשארים לדור הבא', color: '#3aa76d', products: [['p1', 'רכבת עץ', 159, 'רכבת עם 3 קרונות וצבעים טבעיים.', '🚂'], ['p2', 'קוביות בנייה', 89, '50 קוביות עץ מלא.', '🧱']] },
  ].forEach((d) => {
    const s = DEMO.slots.find((x) => x.id === d.slot);
    s.status = 'open';
    s.store = { ...d, demo: true, products: d.products.map(([id, name, price, description, emoji]) => ({ id: `m.${d.id}.${id}`, name, price, description, emoji })) };
  });

  // עמדות ההדגמה של חנות הדגל (רק בקניון המקורה) – מסומנות "הדגמה" בכל מקום
  const PODS_RAW = [
    { id: 'demo-cell', slot: 'F1', name: 'סלולר ואביזרים', tagline: 'עמדת הדגמה · חנות הדגל S.Y', color: '#1e6bff', products: [['p1', 'מטען מהיר 25W', 79, 'מטען קיר USB-C עם טעינה מהירה.', '🔌'], ['p2', 'אוזניות אלחוטיות', 199, 'ביטול רעשים, עד 24 שעות עם הנרתיק.', '🎧'], ['p3', 'מגן מסך זכוכית', 49, 'זכוכית מחוסמת 9H, התקנה במקום.', '📱'], ['p4', 'מעמד לרכב', 69, 'תפס מגנטי לפתח המזגן.', '🚗']] },
    { id: 'demo-pc', slot: 'F2', name: 'מחשבים וגיימינג', tagline: 'עמדת הדגמה · חנות הדגל S.Y', color: '#7b3fe4', products: [['p1', 'עכבר גיימינג', 149, 'חיישן 16K DPI ותאורה מתכווננת.', '🖱️'], ['p2', 'מקלדת מכנית', 299, 'מתגים שקטים, עברית/אנגלית.', '⌨️'], ['p3', 'בקר אלחוטי', 229, 'בלוטות׳, למחשב ולטלפון.', '🎮'], ['p4', 'אוזניות גיימינג', 249, 'מיקרופון נשלף, סראונד.', '🎧']] },
    { id: 'demo-vr', slot: 'F3', name: 'אזור VR', tagline: 'עמדת הדגמה · חנות הדגל S.Y', color: '#00a6a6', products: [['p1', 'רצועת ראש נוחה', 129, 'מפזרת משקל, למשקפי Quest.', '🥽'], ['p2', 'ידיות לבקרים', 99, 'אחיזה בטוחה עם רצועות.', '🕹️'], ['p3', 'נרתיק נשיאה', 149, 'קשיח, עם מקום לבקרים ולכבל.', '🧳']] },
  ];
  // בקניון המקורה: בסטות פנויות ברחוב מתמלאות בחנויות לדוגמה (R4 נשאר פנוי – "להשכרה"). שוכר אמיתי תמיד קודם
  const FILL = [
    { id: 'demo-watch', slot: 'L1', name: 'שעונים ותכשיטים', tagline: 'מתנות קטנות שנשארות', color: '#b8860b', products: [['p1', 'שעון יד קלאסי', 349, 'רצועת עור, עמיד במים.', '⌚'], ['p2', 'צמיד כסף', 189, 'כסף 925, סגירה מגנטית.', '📿'], ['p3', 'עגילי זירקון', 129, 'צמד עגילים נוצצים.', '💎']] },
    { id: 'demo-bakery', slot: 'L4', name: 'מאפיית הגלריה', tagline: 'אפוי הבוקר', color: '#c8692b', products: [['p1', 'קרואסון חמאה', 14, 'בצק עלים בחמאה אמיתית.', '🥐'], ['p2', 'עוגיות שוקולד', 39, 'קופסה של 12 עוגיות.', '🍪'], ['p3', 'מארז קאפקייקס', 59, '6 קאפקייקס בטעמים.', '🧁']] },
    { id: 'demo-sport', slot: 'R1', name: 'ספורט ופנאי', tagline: 'לזוז בכיף', color: '#e63946', products: [['p1', 'כדורגל מקצועי', 99, 'מידה 5, תפרים ידניים.', '⚽'], ['p2', 'בקבוק ספורט', 59, 'נירוסטה, שומר קור 24 שעות.', '🥤'], ['p3', 'מזרן יוגה', 129, 'עובי 6 מ״מ, נגד החלקה.', '🧘']] },
    { id: 'demo-books', slot: 'R3', name: 'ספרים ומשחקים', tagline: 'לערבים משפחתיים', color: '#3d5a80', products: [['p1', 'ספר מתכונים', 89, 'מטבח ביתי ב-100 מתכונים.', '📖'], ['p2', 'משחק קופסה', 149, 'לכל המשפחה, מגיל 8.', '🎲'], ['p3', 'פאזל 1000 חלקים', 79, 'נוף ים תיכוני.', '🧩']] },
  ];
  const asSlot = (d) => ({ id: d.slot, status: 'open', store: { ...d, demo: true, plan: 'kiosk', products: d.products.map(([id, name, price, description, emoji]) => ({ id: `m.${d.id}.${id}`, name, price, description, emoji })) } });
  const FILLS = Object.fromEntries(FILL.map((d) => [d.slot, asSlot(d)]));
  const PODS = PODS_RAW.map(asSlot);

  /* ---------- טקסטורות מצוירות ---------- */
  function canvasTex(w, hgt, draw) {
    const c = document.createElement('canvas'); c.width = w; c.height = hgt;
    draw(c.getContext('2d'), w, hgt);
    const t = new THREE.CanvasTexture(c);
    if ('colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace;
    t.anisotropy = 8;
    return t;
  }
  function signTex(store, free) {
    return canvasTex(1400, 200, (x, W, H) => {
      x.fillStyle = '#fbfaf7'; x.fillRect(0, 0, W, H);
      const col = free ? '#ffd21f' : store.color;
      // סמל צבעוני קטן + שם העסק בכתב נקי
      x.fillStyle = col; if (x.roundRect) { x.beginPath(); x.roundRect(W - 150, 50, 100, 100, 22); x.fill(); } else x.fillRect(W - 150, 50, 100, 100);
      x.fillStyle = '#ffffff'; x.font = `800 58px ${FONT}`; x.textAlign = 'center'; x.textBaseline = 'middle'; x.direction = 'rtl';
      x.fillText(free ? '+' : (store.name || '').trim().charAt(0), W - 100, 102);
      x.textAlign = 'right';
      x.fillStyle = '#121620'; x.font = `700 78px ${FONT}`;
      x.fillText(free ? 'מקום פנוי להשכרה' : store.name, W - 190, H * 0.42);
      x.fillStyle = '#6a7180'; x.font = `400 34px ${FONT}`;
      x.fillText(free ? 'S.Y MALL · פתחו כאן את החנות שלכם' : (store.tagline || ''), W - 190, H * 0.78);
    });
  }
  function productTex(p, color) {
    return canvasTex(512, 512, (x, W, H) => {
      const g = x.createLinearGradient(0, 0, W, H); g.addColorStop(0, '#ffffff'); g.addColorStop(1, '#ecebe7');
      x.fillStyle = g; x.fillRect(0, 0, W, H);
      x.fillStyle = color; x.globalAlpha = 0.14; x.beginPath(); x.arc(W / 2, H * 0.44, W * 0.34, 0, 7); x.fill(); x.globalAlpha = 1;
      x.textAlign = 'center'; x.textBaseline = 'middle';
      x.font = `220px "Apple Color Emoji","Segoe UI Emoji","Noto Color Emoji",sans-serif`;
      x.fillText(p.emoji || '🛍️', W / 2, H * 0.45);
    });
  }
  function tagTex(p) {
    return canvasTex(512, 128, (x, W, H) => {
      x.fillStyle = '#ffffff'; x.fillRect(0, 0, W, H);
      x.direction = 'rtl'; x.textAlign = 'right'; x.textBaseline = 'middle';
      x.fillStyle = '#0b1222'; x.font = `600 40px ${FONT}`;
      let name = p.name; while (x.measureText(name).width > W * 0.62 && name.length > 4) name = name.slice(0, -2);
      if (name !== p.name) name += '…';
      x.fillText(name, W - 22, H / 2);
      x.textAlign = 'left'; x.font = `800 44px ${FONT}`; x.fillStyle = '#0b1222';
      x.fillText(fmt(p.price), 22, H / 2);
    });
  }
  function posterTex(plans) {
    const from = Math.min(...plans.map((p) => p.price));
    return canvasTex(800, 560, (x, W, H) => {
      const g = x.createLinearGradient(0, 0, 0, H); g.addColorStop(0, '#0d1a36'); g.addColorStop(1, '#070b16');
      x.fillStyle = g; x.fillRect(0, 0, W, H);
      x.strokeStyle = '#ffd21f'; x.lineWidth = 10; x.strokeRect(5, 5, W - 10, H - 10);
      x.direction = 'rtl'; x.textAlign = 'center'; x.textBaseline = 'middle';
      x.fillStyle = '#ffd21f'; x.font = `900 70px ${FONT}`; x.fillText('החנות שלכם כאן', W / 2, 120);
      x.fillStyle = '#ffffff'; x.font = `500 40px ${FONT}`; x.fillText(`מנוי חודשי החל מ-${from} ₪`, W / 2, 230);
      x.fillText('ביטול בכל חודש · בלי דמי הקמה', W / 2, 300);
      x.fillStyle = '#ffd21f'; x.beginPath(); if (x.roundRect) x.roundRect(W / 2 - 200, 380, 400, 100, 22); else x.rect(W / 2 - 200, 380, 400, 100); x.fill();
      x.fillStyle = '#0b1222'; x.font = `800 46px ${FONT}`; x.fillText('לחצו לפרטים', W / 2, 432);
    });
  }

  /* ---------- בניית חנות ---------- */
  const M = {};
  function mats() {
    if (M.frame) return M;
    M.frame = new THREE.MeshStandardMaterial({ color: '#16181d', roughness: 0.3, metalness: 0.85 });
    M.wall = new THREE.MeshStandardMaterial({ color: '#f4f3ef', roughness: 0.9 });
    M.ceil = new THREE.MeshStandardMaterial({ color: '#ffffff', roughness: 0.9 });
    const wood = (() => { // טקסטורת אלון עדינה
      const t = canvasTex(512, 512, (x, W, H) => {
        x.fillStyle = '#c9a57a'; x.fillRect(0, 0, W, H);
        for (let i = 0; i < 220; i++) { const y = Math.random() * H; x.strokeStyle = `rgba(${90 + Math.random() * 40},${60 + Math.random() * 30},${30},${0.08 + Math.random() * 0.12})`; x.lineWidth = 1 + Math.random() * 2; x.beginPath(); x.moveTo(0, y); x.bezierCurveTo(W * 0.3, y + 6 * Math.sin(i), W * 0.6, y - 5, W, y + 3); x.stroke(); }
        for (let k = 0; k < 6; k++) { x.fillStyle = 'rgba(80,55,30,0.18)'; x.fillRect(0, (k * H) / 6, W, 2); }
      });
      t.wrapS = t.wrapT = THREE.RepeatWrapping; t.repeat.set(2, 2); return t;
    })();
    M.floor = new THREE.MeshStandardMaterial({ map: wood, roughness: 0.55 });
    M.wood = new THREE.MeshStandardMaterial({ map: wood, roughness: 0.5 });
    M.white = new THREE.MeshStandardMaterial({ color: '#ffffff', roughness: 0.4 });
    M.glass = new THREE.MeshPhysicalMaterial({ color: '#ffffff', roughness: 0.05, transmission: 0, transparent: true, opacity: 0.12, metalness: 0.1, clearcoat: 1 });
    M.led = new THREE.MeshBasicMaterial({ color: '#fff6e6', toneMapped: false });
    return M;
  }
  const box = (w, hh, d, m, x, y, z) => { const o = new THREE.Mesh(new THREE.BoxGeometry(w, hh, d), m); o.position.set(x, y, z); o.castShadow = o.receiveShadow = true; return o; };

  /* ---------- בסטה (דוכן שוק) ---------- */
  const VENDORS = ['Female_Adult_17', 'Male_Adult_09', 'Female_Adult_01', 'Male_Adult_16', 'Female_Adult_08', 'Male_Adult_08'];
  const vendors = [];
  let stallP = null;
  function stallModel() {
    if (stallP) return stallP;
    stallP = new Promise((res) => {
      if (!THREE.GLTFLoader) return res(null);
      new THREE.GLTFLoader().load('assets/models/mall/stall.glb', (gltf) => {
        gltf.scene.traverse((o) => {
          if (!o.isMesh) return;
          const map = o.material.map;
          if (map) { map.anisotropy = 8; map.colorSpace = THREE.SRGBColorSpace; }
          o.material = new THREE.MeshBasicMaterial({ map, toneMapped: false });
          o.castShadow = true;
        });
        res(gltf.scene);
      }, undefined, (e) => { console.warn('stall model', e); res(null); });
    });
    return stallP;
  }

  function buildSlot(root, slot, plans) {
    const pose = slotPose(slot.id);
    const store = slot.status === 'open' ? slot.store : null;
    const free = !store;
    const W = 2.6, FRONT_H = 2.35, TOP = 0.975;
    const m = mats();
    const g = new THREE.Group();
    g.position.set(pose.x, 0, pose.z); g.rotation.y = pose.ry;
    // גרסה פשוטה עד שהמודל מבלנדר נטען
    const shell = new THREE.Group(); g.add(shell);
    shell.add(box(W, 0.95, 0.6, m.wood, 0, 0.475, -0.3));
    [-1, 1].forEach((s2) => shell.add(box(0.05, FRONT_H, 0.05, m.frame, s2 * W / 2, FRONT_H / 2, -0.05)));
    stallModel().then((tpl) => { if (!tpl) return; g.remove(shell); g.add(tpl.clone()); });
    // שוליית הסוכך בצבע המותג
    const col = free ? '#ffd21f' : store.color;
    const val = new THREE.Mesh(new THREE.PlaneGeometry(W + 0.3, 0.2), new THREE.MeshStandardMaterial({ map: valanceTex(col), transparent: true, side: THREE.DoubleSide, roughness: 0.8 }));
    val.position.set(0, FRONT_H - 0.2, 0.41); g.add(val);
    // שלט
    const sign = new THREE.Mesh(new THREE.PlaneGeometry(W, W / 7.5), new THREE.MeshBasicMaterial({ map: signTex(store, free), toneMapped: false }));
    sign.position.set(0, FRONT_H + 0.12, 0.45); g.add(sign);
    const hits = [];
    if (free) {
      const poster = new THREE.Mesh(new THREE.PlaneGeometry(1.3, 0.91), new THREE.MeshBasicMaterial({ map: posterTex(plans), toneMapped: false }));
      poster.position.set(0, TOP + 0.5, -0.25); poster.rotation.x = -0.12; g.add(poster);
      g.add(box(1.36, 0.97, 0.03, m.frame, 0, TOP + 0.5, -0.27));
      hits.push({ local: new THREE.Vector3(0, TOP + 0.5, -0.2), w: 1.4, h: 1.0, act: () => Rent.open() });
    } else {
      const loader = new THREE.TextureLoader();
      const ps = store.products.slice(0, 6);
      ps.forEach((p, i) => {
        // עד 3 על הדלפק, עוד 3 על המדף העליון
        const onCounter = i < 3;
        const n = onCounter ? Math.min(3, ps.length) : ps.length - 3;
        const k = onCounter ? i : i - 3;
        const x = (k - (n - 1) / 2) * (onCounter ? 0.78 : 0.6);
        const size = onCounter ? 0.5 : 0.34;
        const y = onCounter ? TOP + 0.04 + size / 2 + 0.03 : 1.55 + 0.02 + size / 2;
        const z = onCounter ? -0.12 : -1.3;
        const card = new THREE.Group();
        card.position.set(x, y, z); card.rotation.x = onCounter ? -0.22 : 0;
        card.add(box(size + 0.04, size + 0.04, 0.03, m.white, 0, 0, -0.016));
        const mat = new THREE.MeshStandardMaterial({ roughness: 0.6 });
        if (p.image) loader.load(p.image, (t) => { if ('colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace; mat.map = t; mat.needsUpdate = true; });
        else mat.map = productTex(p, col);
        const pic = new THREE.Mesh(new THREE.PlaneGeometry(size, size), mat); pic.position.z = 0.001; card.add(pic);
        const tag = new THREE.Mesh(new THREE.PlaneGeometry(size + 0.04, (size + 0.04) / 4), new THREE.MeshBasicMaterial({ map: tagTex(p), toneMapped: false }));
        tag.position.set(0, -size / 2 - (size + 0.04) / 8 - 0.01, 0.002); card.add(tag);
        g.add(card);
        hits.push({ local: new THREE.Vector3(x, y - 0.04, z + 0.05), w: size + 0.08, h: size + 0.2, act: () => Sheet.open(p.id) });
      });
      // מוכר/ת מאחורי הדלפק
      const C = window.StoreCharacters;
      if (C && C.person) {
        let hsh = 0; for (const ch of store.id) hsh = (hsh * 31 + ch.charCodeAt(0)) >>> 0;
        const v = C.person({ avatar: VENDORS[hsh % VENDORS.length], idle: hsh % 2 ? 'talk' : 'look' });
        v.object.position.set(0.35, 0, -0.85);
        g.add(v.object);
        vendors.push(v);
      }
    }
    root.object3D.add(g);
    g.updateMatrixWorld(true);
    hits.forEach((ht) => {
      const e = document.createElement('a-entity');
      const wp = g.localToWorld(ht.local.clone());
      e.setAttribute('geometry', `primitive: plane; width: ${ht.w}; height: ${ht.h}`);
      e.setAttribute('material', 'opacity: 0; transparent: true; depthWrite: false');
      e.setAttribute('position', `${wp.x} ${wp.y} ${wp.z}`);
      e.setAttribute('rotation', `0 ${THREE.MathUtils.radToDeg(pose.ry)} 0`);
      e.classList.add('clickable');
      e.addEventListener('click', ht.act);
      root.appendChild(e);
    });
    // הבסטה חוסמת הליכה (דלפק, מדף ועמודים)
    const obst = window.StorePlaza && window.StorePlaza.obstacles;
    if (obst) {
      [-0.9, 0, 0.9].forEach((x) => { const p = g.localToWorld(new THREE.Vector3(x, 0, -0.55)); obst.push([p.x, p.z, 0.6]); });
      [-0.9, 0, 0.9].forEach((x) => { const p = g.localToWorld(new THREE.Vector3(x, 0, -1.25)); obst.push([p.x, p.z, 0.5]); });
      // קצה הסוכך – כדי שהמצלמה לא תיכנס לתוך הבסטה שממול
      [-1.1, -0.4, 0.4, 1.1].forEach((x) => { const p = g.localToWorld(new THREE.Vector3(x, 0, 0.15)); obst.push([p.x, p.z, 0.45]); });
    }
    return g;
  }
  function valanceTex(col) {
    return canvasTex(512, 64, (x, W, H) => {
      x.clearRect(0, 0, W, H);
      x.fillStyle = col;
      x.beginPath(); x.moveTo(0, 0); x.lineTo(W, 0); x.lineTo(W, H * 0.45);
      const n = 9, sw = W / n;
      for (let i = n; i > 0; i--) x.quadraticCurveTo(i * sw - sw / 2, H * 1.0, (i - 1) * sw, H * 0.45);
      x.closePath(); x.fill();
      x.fillStyle = 'rgba(255,255,255,0.85)'; x.fillRect(0, H * 0.12, W, 3);
    });
  }

  /* ---------- מוצרי המתחם בתוך הסל ---------- */
  const Mall = {
    data: null, stores: [],
    register(data) {
      this.data = data;
      this.stores = data.slots.filter((s) => s.status === 'open').map((s) => s.store);
      const list = window.PRODUCTS;
      this.stores.forEach((st) => st.products.forEach((p) => {
        if (list.some((x) => x.id === p.id)) return;
        list.push({ id: p.id, name: GAL && st.demo ? `${p.name} (הדגמה)` : p.name, price: p.price, description: p.description || '', category: 'mall', display: 'none', image: p.image || null, emoji: p.emoji || null, store: st.name, storeId: st.id, demo: !!st.demo, mall: true });
      }));
      const C = V() && V().Cart;
      if (C) C.listeners.forEach((fn) => fn());
    },
    product(id) { return window.PRODUCTS.find((p) => p.id === id); },
    store(id) { return this.stores.find((s) => s.id === id); },
  };

  /* חלון מוצר של המתחם (כמו החלון של מוצרי המשאית) */
  const Sheet = {
    id: null, qty: 1,
    open(id) {
      const p = Mall.product(id); if (!p) return;
      const st = Mall.store(p.storeId) || {};
      this.id = id; this.qty = 1;
      const el = $('#mall-sheet'); el.innerHTML = '';
      const close = h('button', 'drawer-x', '×'); close.type = 'button'; close.setAttribute('aria-label', 'סגירה'); close.addEventListener('click', () => this.close());
      const pic = h('div', 'ms-pic');
      if (p.image) { const img = h('img'); img.src = p.image; img.alt = p.name; pic.append(img); } else pic.textContent = p.emoji || '🛍️';
      pic.style.setProperty('--c', st.color || '#1e6bff');
      const eyebrow = h('p', 'ms-store'); const dot = h('i'); dot.style.background = st.color || '#1e6bff'; eyebrow.append(dot, document.createTextNode(` ${p.store}`));
      const qtyBox = h('div', 'ms-qty');
      const minus = h('button', null, '−'), plus = h('button', null, '+'), q = h('span', null, '1');
      [minus, plus].forEach((b) => { b.type = 'button'; });
      minus.setAttribute('aria-label', 'פחות'); plus.setAttribute('aria-label', 'יותר');
      minus.addEventListener('click', () => { this.qty = Math.max(1, this.qty - 1); q.textContent = this.qty; add.textContent = addLabel(); });
      plus.addEventListener('click', () => { this.qty = Math.min(99, this.qty + 1); q.textContent = this.qty; add.textContent = addLabel(); });
      qtyBox.append(plus, q, minus);
      const sell = !p.demo || GAL; // בקניון המקורה אפשר להוסיף גם מוצרי הדגמה (קנייה לדוגמה, בלי חיוב)
      const addLabel = () => (!sell ? 'חנות לדוגמה – לא למכירה' : `הוספה לסל${p.demo ? ' (הדגמה)' : ''} · ${fmt(p.price * this.qty)}`);
      const add = h('button', 'ms-add', addLabel()); add.type = 'button'; add.disabled = !sell;
      add.addEventListener('click', () => {
        V().Cart.add(p, null, this.qty);
        V().toast && V().toast(`נוסף לסל: ${p.name}`);
        this.close();
      });
      const more = h('div', 'ms-more');
      (st.products || []).filter((x) => x.id !== id).slice(0, 4).forEach((x) => {
        const b = h('button', null); b.type = 'button';
        b.append(h('span', 'e', x.emoji || '🛍️'), h('span', null, x.name), h('b', null, fmt(x.price)));
        if (x.image) { const im = h('img'); im.src = x.image; im.alt = ''; b.querySelector('.e').replaceWith(im); }
        b.addEventListener('click', () => this.open(x.id));
        more.append(b);
      });
      el.append(close, pic, eyebrow, h('h2', null, p.name), h('p', 'ms-price', fmt(p.price)), h('p', 'ms-stock', p.demo ? '✓ זמין · מוצר הדגמה – הקנייה לדוגמה, ללא חיוב' : '✓ במלאי · משלוח עד הבית'), h('p', 'ms-desc', p.description || ''), h('div', 'ms-row'), add);
      el.querySelector('.ms-row').append(h('span', null, 'כמות'), qtyBox);
      if (more.children.length) el.append(h('p', 'ms-sub', `עוד מ${p.store}`), more);
      el.append(h('p', 'ms-note', 'משלוח עד הבית דרך קופת המתחם · תשלום מאובטח ב-PayPal'));
      if (V().Sheet) V().Sheet.close();
      el.hidden = false;
      document.body.classList.add('sheet-open');
      close.focus();
    },
    close() { $('#mall-sheet').hidden = true; this.id = null; document.body.classList.remove('sheet-open'); },
  };

  /* מדריך המתחם: רשימת החנויות + מעבר אליהן */
  /* השכרת חנות: חלון עם קישורים אמיתיים (חלונות קופצים נחסמים בתוך אפליקציות) */
  const RENT_URL = 'https://phonetruck.co.il';
  const RENT_PHONE = '052-546-6304';
  const Rent = {
    open() {
      const el = $('#mall-sheet'); el.innerHTML = '';
      const close = h('button', 'drawer-x', '×'); close.type = 'button'; close.setAttribute('aria-label', 'סגירה'); close.addEventListener('click', () => this.close());
      el.append(close, h('p', 'ms-store', 'S.Y MALL'), h('h2', null, 'פתחו חנות במתחם'));
      el.append(h('p', 'ms-desc', 'החנות שלכם עומדת ברחבה ליד משאית S.Y, והמבקרים קונים ממנה בסל אחד עם משלוח עד הבית. מנוי חודשי, בלי דמי הקמה, ביטול בכל חודש.'));
      const plans = (Mall.data && Mall.data.plans) || DEMO.plans;
      const list = h('div', 'dir-list');
      plans.forEach((p) => { const row = h('div', 'dir-item'); const t = h('span'); t.append(h('b', null, p.name), h('small', null, `${fmt(p.price)} לחודש`)); row.append(t); list.append(row); });
      const site = h('a', 'ms-add', 'מילוי פרטים באתר phonetruck.co.il'); site.href = RENT_URL; site.target = '_blank'; site.rel = 'noopener';
      const call = h('a', 'ms-add ms-call', `התקשרו ${RENT_PHONE}`); call.href = 'tel:' + RENT_PHONE.replace(/\D/g, '');
      el.append(site, call, h('p', 'ms-sub', 'מסלולים'), list);
      if (location.protocol.startsWith('http') && !/claude/.test(location.hostname)) {
        const reg = h('a', 'ms-sub-link', 'או הרשמה ותשלום ישירות כאן'); reg.href = 'merchant.html'; el.append(reg);
      }
      if (V().Sheet) V().Sheet.close();
      el.hidden = false; document.body.classList.add('sheet-open'); close.focus();
    },
    close() { $('#mall-sheet').hidden = true; document.body.classList.remove('sheet-open'); },
  };

  const Directory = {
    open() {
      const el = $('#mall-dir'); el.innerHTML = '';
      const close = h('button', 'drawer-x', '×'); close.type = 'button'; close.setAttribute('aria-label', 'סגירה'); close.addEventListener('click', () => this.close());
      el.append(close, h('p', 'ms-store', 'S.Y MALL'), h('h2', null, 'מדריך המתחם'));
      const list = h('div', 'dir-list');
      (Mall.data ? Mall.data.slots : []).forEach((s) => {
        const b = h('button', 'dir-item'); b.type = 'button';
        const sw = h('i'); sw.style.background = s.store ? s.store.color : 'transparent'; if (!s.store) sw.className = 'free';
        const floorName = isF1(s.id) ? 'קומה 1' : GAL ? (s.id[0] === 'F' ? 'חנות הדגל' : 'הגלריה') : 'רחבה';
        const txt = h('span'); txt.append(h('b', null, s.store ? s.store.name : 'מקום פנוי להשכרה'), h('small', null, `${floorName} · ${s.store ? (s.store.tagline || '') : 'פתחו כאן בסטה במנוי חודשי'}`));
        b.append(sw, txt);
        b.addEventListener('click', () => { this.close(); go(s.id); });
        list.append(b);
      });
      const cta = h('button', 'ms-add dir-cta', 'פתחו חנות במתחם'); cta.type = 'button'; cta.addEventListener('click', () => Rent.open());
      el.append(list, cta);
      el.hidden = false; document.body.classList.add('sheet-open'); close.focus();
    },
    close() { $('#mall-dir').hidden = true; document.body.classList.remove('sheet-open'); },
  };
  function go(slotId) {
    const p = slotPose(slotId);
    const slot = Mall.data && Mall.data.slots.find((x) => x.id === slotId);
    setTimeout(() => {
      if (!V().Shelf || GAL) return; // בקניון המקורה: תווית הבסטה וקטלוג הבסטה במקום הפס
      if (slot && slot.store) V().Shelf.show(slot.store.name, slot.store.products.map((x) => Mall.product(x.id)).filter(Boolean));
      else V().Shelf.show('', []);
    }, 50);
    // עומדים במעבר מול הבסטה ומסתכלים עליה (מעבר בין קומות – במעלית)
    // 2 מטר מול חזית הבסטה (החזית פונה ל-+z המקומי), במבט אליה
    const dd = GAL ? 2.5 : 2.0;
    V().Nav.go({ x: p.x + Math.sin(p.ry) * dd, z: p.z + Math.cos(p.ry) * dd, yaw: p.ry, pitch: GAL ? -0.06 : -0.12 });
  }

  AFRAME.registerComponent('mall', {
    tick(t, dt) { const s = Math.min(dt, 50) / 1000; vendors.forEach((v) => v.update(s, 0)); },
    init() {
      const build = (data) => {
        if (GAL) data = { ...data, slots: [...PODS, ...data.slots.filter((x) => x.id[0] !== 'F').map((x) => (x.status !== 'open' && FILLS[x.id] ? FILLS[x.id] : x))] };
        Mall.register(data);
        data.slots.forEach((s) => buildSlot(this.el, s, data.plans));
      };
      const start = () => {
        fetch('/api/mall').then((r) => (r.ok ? r.json() : Promise.reject())).then(build).catch(() => build(DEMO));
      };
      if (document.body.classList.contains('store-ready')) start();
      else { const iv = setInterval(() => { if (document.body.classList.contains('store-ready')) { clearInterval(iv); start(); } }, 300); }
      document.addEventListener('keydown', (e) => { if (e.key === 'Escape') { if (!$('#mall-sheet').hidden) Sheet.close(); if (!$('#mall-dir').hidden) Directory.close(); } });
      const zb = $('#zones-mall'); if (zb) zb.addEventListener('click', () => Directory.open());
    },
  });

  window.StoreMall = { Mall, Sheet, Directory, Rent, go, slotPose, isF1, GAL };
})();
