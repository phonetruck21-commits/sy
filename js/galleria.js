/* S.Y Galleria – גרסת הפיתוח של הקניון המקורה (נטען רק עם ?world=galleria).
 * שדרה מקורה עם גג זכוכית מקושת על קשתות פלדה, רצפת אבן, קומת גלריה עם מעקה זכוכית,
 * חזית חנות הדגל של S.Y בקצה (המשאית עומדת בתוכה), בסטות משני צדי המעבר,
 * שמש נמוכה וחמימה שמטילה את צללי הקשתות על הרצפה, ואלומות אור באוויר.
 * בנוסף: תווית "מה יש כאן" כשמתקרבים לבסטה, קטלוג בסטה, והזמנה לדוגמה כשהתשלום לא מחובר.
 */
(function () {
  'use strict';
  const W = window.StoreWorld;
  if (!W || !W.galleria) { AFRAME.registerComponent('galleria', {}); return; }
  const $ = (s) => document.querySelector(s);
  const h = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text !== undefined) e.textContent = text; return e; };
  const FONT = '"Heebo", "Segoe UI", Arial, sans-serif';
  const fmt = (n) => `${Number(n).toLocaleString('he-IL')} ₪`;
  const V = () => window.VRStore;
  const SM = () => window.StoreMall;

  // מידות השדרה (מטרים). x=0 במרכז המעבר, המשאית בראשית ופונה ל-+z, הכניסה ב-z גדול
  const G = { X: 10.5, Z0: -6, Z1: 34, DECK: 4.8, EAVE: 9.2, RISE: 3.4, BAY: 4, EDGE: 8.7 };
  const ENTRY = { x: 0, z: 30.5 };
  const LOW = /Android|iPhone|iPad|Mobile|OculusBrowser|Quest/i.test(navigator.userAgent) || (window.matchMedia && matchMedia('(pointer: coarse)').matches);
  const SUN_DIR = new THREE.Vector3(-0.42, 0.62, -0.66).normalize(); // לכיוון השמש: נמוכה, משמאל-מקדימה
  W.G = G; W.low = LOW;

  /* ---------- פריסה: נקודות מבט, הליכה וגובה רצפה ---------- */
  const Tk = window.StoreTruck, T = Tk.T;
  Object.assign(Tk.VIEWS.find((v) => v.id === 'outside'), { label: 'כניסה לקניון', x: ENTRY.x, z: ENTRY.z, yaw: 0, pitch: 0.03 });
  Tk.VIEWS.splice(1, 0, { id: 'flagship', label: 'חנות הדגל', x: 0, z: 6.6, yaw: 0, pitch: 0.02 });
  const OB = () => (window.StorePlaza && window.StorePlaza.obstacles) || [];
  const inner = Tk.walkable.bind(Tk), floorAt = Tk.floorAt.bind(Tk);
  Tk.walkable = (x, z) => {
    if (z < -40 || Tk.inInterior(x, z) || Tk.inSteps(x, z)) return inner(x, z);
    if (x > T.X0 - 0.3 && x < T.CAB_X1 + 0.3 && z > T.Z0 - 0.3 && z < T.Z1 + 0.25) return false;
    if (Math.abs(x) > G.X - 0.75 || z < G.Z0 + 0.7 || z > G.Z1 - 0.6) return false;
    return !OB().some(([ox, oz, r]) => oz > -40 && Math.hypot(x - ox, z - oz) < r - 0.15);
  };
  Tk.floorAt = (x, z) => (z < -40 || Tk.inInterior(x, z) || Tk.inSteps(x, z) ? floorAt(x, z) : 0);

  /* ---------- חומרים ---------- */
  const TL = new THREE.TextureLoader();
  function tex(name, rx, ry, srgb) {
    const t = TL.load(`assets/textures/${name}.webp`);
    t.wrapS = t.wrapT = THREE.RepeatWrapping; t.repeat.set(rx, ry); t.anisotropy = 8;
    if (srgb && 'colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace;
    return t;
  }
  function pbr(name, rx, ry, o = {}) {
    return new THREE.MeshStandardMaterial({
      map: tex(`${name}-diff`, rx, ry, true), normalMap: tex(`${name}-nor`, rx, ry), roughnessMap: tex(`${name}-rough`, rx, ry),
      color: o.color || '#ffffff', roughness: o.roughness === undefined ? 1 : o.roughness, metalness: 0,
      normalScale: new THREE.Vector2(o.normal || 1, o.normal || 1), envMapIntensity: o.env === undefined ? 1 : o.env,
    });
  }
  function canvasTex(w, hh, draw) {
    const c = document.createElement('canvas'); c.width = w; c.height = hh;
    draw(c.getContext('2d'), w, hh);
    const t = new THREE.CanvasTexture(c);
    if ('colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace;
    t.anisotropy = 8;
    return t;
  }
  const M = {};
  function mats() {
    if (M.floor) return M;
    // אבן גדולה (80×80 ס״מ) בגוון חול, מלוטשת למחצה – משקפת את האור מהגג
    M.floor = pbr('large-floor-tiles-02', (2 * G.X) / 2.4, (G.Z1 - G.Z0 + 26) / 2.4, { color: '#f1e6d4', roughness: 0.62, env: 1.3, normal: 0.6 });
    M.stucco = pbr('white-stucco', 6, 3, { color: '#f3eee6', roughness: 1 });
    M.wood = pbr('oak-veneer-01', 1, 1, { color: '#ead6b8', roughness: 0.7 });
    M.steel = new THREE.MeshStandardMaterial({ color: '#30353d', roughness: 0.38, metalness: 0.8 });
    M.white = new THREE.MeshStandardMaterial({ color: '#f6f4ef', roughness: 0.85 });
    M.chrome = new THREE.MeshStandardMaterial({ color: '#d4d7dc', roughness: 0.18, metalness: 1 });
    M.brass = new THREE.MeshStandardMaterial({ color: '#c9a35b', roughness: 0.28, metalness: 1 });
    M.dark = new THREE.MeshStandardMaterial({ color: '#151a24', roughness: 0.45, metalness: 0.2 });
    M.stone = new THREE.MeshStandardMaterial({ color: '#2a2e35', roughness: 0.3, metalness: 0.1 });
    M.glass = new THREE.MeshStandardMaterial({ color: '#d9ecf2', roughness: 0.04, metalness: 0.2, transparent: true, opacity: 0.12, depthWrite: false, side: THREE.DoubleSide, envMapIntensity: 1.6 });
    M.rail = new THREE.MeshStandardMaterial({ color: '#cfe5df', roughness: 0.05, metalness: 0.1, transparent: true, opacity: 0.2, depthWrite: false, side: THREE.DoubleSide, envMapIntensity: 1.4 });
    M.led = new THREE.MeshBasicMaterial({ color: '#fff1d6', toneMapped: false });
    M.leaf = new THREE.MeshStandardMaterial({ color: '#5d7444', roughness: 0.95 });
    M.soil = new THREE.MeshStandardMaterial({ color: '#3b2e22', roughness: 1 });
    return M;
  }

  /* קופסאות זהות נאספות למופע אחד לכל חומר (InstancedMesh) – מעט קריאות ציור */
  const UNIT = new THREE.BoxGeometry(1, 1, 1);
  const batch = new Map();
  const _m = new THREE.Matrix4(), _q = new THREE.Quaternion(), _e = new THREE.Euler(), _s = new THREE.Vector3(), _p = new THREE.Vector3();
  function bx(mat, w, hh, d, x, y, z, rx = 0, ry = 0, rz = 0) {
    _e.set(rx, ry, rz); _q.setFromEuler(_e);
    _m.compose(_p.set(x, y, z), _q, _s.set(w, hh, d));
    if (!batch.has(mat)) batch.set(mat, []);
    batch.get(mat).push(_m.clone());
  }
  function flush(group) {
    batch.forEach((list, mat) => {
      const im = new THREE.InstancedMesh(UNIT, mat, list.length);
      list.forEach((m, i) => im.setMatrixAt(i, m));
      im.castShadow = !mat.transparent && !mat.isMeshBasicMaterial; im.receiveShadow = !mat.isMeshBasicMaterial;
      im.computeBoundingSphere();
      group.add(im);
    });
    batch.clear();
  }
  function mesh(geo, mat, pos, rot, cast = true) {
    const o = new THREE.Mesh(geo, mat);
    if (pos) o.position.set(...pos);
    if (rot) o.rotation.set(...rot);
    o.castShadow = cast && !mat.transparent; o.receiveShadow = !mat.isMeshBasicMaterial;
    return o;
  }

  /* ---------- טקסטורות שלטים וחלונות ראווה ---------- */
  function flagshipSign() {
    return canvasTex(2400, 560, (x, Wd, H) => {
      x.fillStyle = '#10141d'; x.fillRect(0, 0, Wd, H);
      x.fillStyle = '#1e6bff'; x.fillRect(0, H - 34, Wd, 34);
      x.fillStyle = '#ffd21f'; x.fillRect(0, H - 46, Wd, 12);
      // תג S.Y צהוב
      x.fillStyle = '#ffd21f';
      if (x.roundRect) { x.beginPath(); x.roundRect(Wd - 520, 70, 400, 380, 48); x.fill(); } else x.fillRect(Wd - 520, 70, 400, 380);
      x.fillStyle = '#10141d'; x.textAlign = 'center'; x.textBaseline = 'middle';
      x.font = `900 210px ${FONT}`; x.fillText('S.Y', Wd - 320, 270);
      x.textAlign = 'right'; x.fillStyle = '#ffffff';
      x.font = `900 190px ${FONT}`; x.fillText('PHONE TRUCK', Wd - 600, 210);
      x.direction = 'rtl'; x.fillStyle = '#ffd21f'; x.font = `700 92px ${FONT}`;
      x.fillText('חנות הדגל · טלפונים · טאבלטים · שעונים · אביזרים', Wd - 600, 380);
    });
  }
  function hangSign(title, sub) {
    return canvasTex(1600, 420, (x, Wd, H) => {
      x.fillStyle = '#10141d'; x.fillRect(0, 0, Wd, H);
      x.fillStyle = '#ffd21f'; x.fillRect(0, 0, 22, H); x.fillRect(Wd - 22, 0, 22, H);
      x.direction = 'rtl'; x.textAlign = 'center'; x.textBaseline = 'middle';
      x.fillStyle = '#ffffff'; x.font = `800 118px ${FONT}`; x.fillText(title, Wd / 2, H * 0.38);
      x.fillStyle = '#ffd21f'; x.font = `500 70px ${FONT}`; x.fillText(sub, Wd / 2, H * 0.75);
    });
  }
  function bandSign(text, sub, i) {
    const cols = ['#10141d', '#24324a', '#3a2e24'];
    return canvasTex(1024, 140, (x, Wd, H) => {
      x.fillStyle = cols[i % cols.length]; x.fillRect(0, 0, Wd, H);
      x.direction = 'rtl'; x.textAlign = 'center'; x.textBaseline = 'middle';
      x.fillStyle = '#f5efe2'; x.font = `700 58px ${FONT}`; x.fillText(text, Wd / 2, sub ? H * 0.4 : H / 2);
      if (sub) { x.fillStyle = '#ffd21f'; x.font = `400 30px ${FONT}`; x.fillText(sub, Wd / 2, H * 0.78); }
    });
  }
  // חלון ראווה: פנים מואר בחום, מדפים וצלליות מוצרים, ופוסטר "להשכרה"
  function shopWindow(i) {
    return canvasTex(512, 512, (x, Wd, H) => {
      const g = x.createLinearGradient(0, 0, 0, H);
      g.addColorStop(0, '#f7e7cc'); g.addColorStop(0.62, '#e9d2ae'); g.addColorStop(0.63, '#c9b08a'); g.addColorStop(1, '#a88f6c');
      x.fillStyle = g; x.fillRect(0, 0, Wd, H);
      for (let k = 0; k < 7; k++) { const gx = 40 + k * 72; const rg = x.createRadialGradient(gx, 18, 2, gx, 18, 60); rg.addColorStop(0, 'rgba(255,250,235,0.95)'); rg.addColorStop(1, 'rgba(255,250,235,0)'); x.fillStyle = rg; x.fillRect(gx - 60, 0, 120, 90); }
      const pal = [['#3d5a80', '#ee6c4d', '#98c1d9'], ['#6d597a', '#b56576', '#eaac8b'], ['#2a9d8f', '#e9c46a', '#264653']][i % 3];
      [0.3, 0.5].forEach((yy, r) => {
        x.fillStyle = '#7b654a'; x.fillRect(24, H * yy, Wd - 48, 8);
        for (let k = 0; k < 9; k++) { x.fillStyle = pal[(k + r) % 3]; const hh = 30 + ((k * 37 + i * 11) % 40); x.fillRect(36 + k * 50, H * yy - hh, 34, hh); }
      });
      // שולחן תצוגה נמוך בחלון – בלי טקסט, כדי שהשלטים היחידים בשדרה יהיו של הבסטות ושל חנות הדגל
      x.fillStyle = '#8a7457'; x.fillRect(Wd * 0.25, H * 0.74, Wd * 0.5, 14);
      x.fillStyle = 'rgba(0,0,0,0.12)'; x.fillRect(Wd * 0.27, H * 0.74 + 14, Wd * 0.46, 60);
    });
  }
  function glowTex() {
    return canvasTex(256, 256, (x, Wd, H) => {
      const g = x.createRadialGradient(Wd / 2, H / 2, 0, Wd / 2, H / 2, Wd / 2);
      g.addColorStop(0, 'rgba(255,236,200,1)'); g.addColorStop(0.5, 'rgba(255,226,180,0.35)'); g.addColorStop(1, 'rgba(255,220,170,0)');
      x.fillStyle = g; x.fillRect(0, 0, Wd, H);
    });
  }
  function shaftTex() {
    return canvasTex(128, 512, (x, Wd, H) => {
      const img = x.createImageData(Wd, H);
      for (let yy = 0; yy < H; yy++) for (let xx = 0; xx < Wd; xx++) {
        const u = (xx / (Wd - 1)) * 2 - 1, v = yy / (H - 1);
        const a = Math.exp(-u * u * 5) * Math.min(1, v * 6) * Math.pow(1 - v, 1.3);
        const k = (yy * Wd + xx) * 4; img.data[k] = 255; img.data[k + 1] = 236; img.data[k + 2] = 205; img.data[k + 3] = Math.round(a * 255);
      }
      x.putImageData(img, 0, 0);
    });
  }

  /* ---------- בניית השדרה ---------- */
  function build(root) {
    const m = mats();
    const g = new THREE.Group();
    const LZ = G.Z1 - G.Z0, CZ = (G.Z0 + G.Z1) / 2;

    // רצפה (כולל רחבה קטנה מחוץ לכניסה)
    const floor = mesh(new THREE.PlaneGeometry(2 * G.X, LZ + 26), m.floor, [0, 0, CZ + 13], [-Math.PI / 2, 0, 0], false);
    g.add(floor);
    // פסי פליז שמסמנים את המעבר, ושטיח אבן כהה מול חנות הדגל
    [-3.9, 3.9].forEach((x) => bx(m.brass, 0.05, 0.006, 24, x, 0.003, 21.5));
    bx(m.stone, 11, 0.008, 3.4, 0, 0.004, 5.0);
    [[0, 3.3, 11, 0.06], [0, 6.7, 11, 0.06]].forEach(([x, z, w, d]) => bx(m.brass, w, 0.01, d, x, 0.006, z));

    // קירות צד: חזיתות חנויות בקומת הקרקע ובקומת הגלריה
    const UNIT_W = 5, units = Math.floor(LZ / UNIT_W);
    const winMats = [0, 1, 2].map((i) => new THREE.MeshBasicMaterial({ map: shopWindow(i), toneMapped: false, color: '#e9e3d8' }));
    const bandMats = [m.dark];
    [-1, 1].forEach((side) => {
      const wx = side * G.X;
      // הקיר עצמו (טיח) מאחורי החזיתות
      const wall = mesh(new THREE.PlaneGeometry(LZ, G.EAVE), m.stucco, [wx, G.EAVE / 2, CZ], [0, -side * Math.PI / 2, 0], false);
      g.add(wall);
      for (let k = 0; k < units; k++) {
        const z0 = G.Z0 + k * UNIT_W, zc = z0 + UNIT_W / 2;
        const skip = side > 0 && zc > 6 && zc < 11; // שם עומדת המעלית
        // עמודון אבן בין החנויות
        bx(m.white, 0.36, G.DECK, 0.6, wx - side * 0.18, G.DECK / 2, z0);
        if (!skip) {
          // חלון ראווה + מסגרת פלדה + שלט
          const win = mesh(new THREE.PlaneGeometry(UNIT_W - 0.8, 2.9), winMats[(k + (side > 0 ? 1 : 0)) % 3], [wx - side * 0.04, 1.55, zc], [0, -side * Math.PI / 2, 0], false);
          g.add(win);
          const gl = mesh(new THREE.PlaneGeometry(UNIT_W - 0.8, 2.9), m.glass, [wx - side * 0.1, 1.55, zc], [0, -side * Math.PI / 2, 0], false);
          g.add(gl);
          bx(m.steel, 0.08, 0.08, UNIT_W - 0.7, wx - side * 0.1, 3.02, zc);
          bx(m.steel, 0.08, 0.12, UNIT_W - 0.7, wx - side * 0.1, 0.06, zc);
          bx(m.steel, 0.06, 2.9, 0.06, wx - side * 0.1, 1.55, zc);
          const band = mesh(new THREE.PlaneGeometry(UNIT_W - 1.2, (UNIT_W - 1.2) / 7.3), bandMats[0], [wx - side * 0.05, 3.62, zc], [0, -side * Math.PI / 2, 0], false);
          g.add(band);
        }
        // קומת הגלריה: חלונות ראווה למעלה
        const up = mesh(new THREE.PlaneGeometry(UNIT_W - 0.9, 2.6), winMats[(k + 2) % 3], [wx - side * 0.04, G.DECK + 1.75, zc], [0, -side * Math.PI / 2, 0], false);
        g.add(up);
        bx(m.white, 0.3, G.EAVE - G.DECK, 0.5, wx - side * 0.15, (G.EAVE + G.DECK) / 2, z0);
        bx(m.dark, 0.06, 0.55, UNIT_W - 0.9, wx - side * 0.05, G.DECK + 3.45, zc);
      }
      // רצפת הגלריה (מרפסת) עם תאורת לד בשפה ומעקה זכוכית
      const deckW = G.X - G.EDGE;
      bx(m.white, deckW, 0.42, LZ, side * (G.EDGE + deckW / 2), G.DECK - 0.21, CZ);
      bx(m.led, 0.02, 0.03, LZ, side * (G.EDGE - 0.01), G.DECK - 0.38, CZ);
      g.add(mesh(new THREE.PlaneGeometry(LZ, 1.05), m.rail, [side * (G.EDGE + 0.06), G.DECK + 0.55, CZ], [0, Math.PI / 2, 0], false));
      bx(m.chrome, 0.07, 0.05, LZ, side * (G.EDGE + 0.06), G.DECK + 1.1, CZ);
      for (let z = G.Z0 + 1; z < G.Z1; z += 1.6) bx(m.chrome, 0.03, 1.05, 0.03, side * (G.EDGE + 0.06), G.DECK + 0.55, z);
      // נקודות אור בתקרת המרפסת
      for (let z = G.Z0 + 1; z < G.Z1; z += 2) bx(m.led, 0.16, 0.01, 0.16, side * (G.EDGE + deckW / 2), G.DECK - 0.425, z);
      // עמודי פלדה עגולים שנושאים את המרפסת
      for (let z = G.Z0 + 4; z < G.Z1 - 1; z += 8) {
        const col = mesh(new THREE.CylinderGeometry(0.16, 0.16, G.DECK - 0.42, 20), m.steel, [side * (G.EDGE + 0.35), (G.DECK - 0.42) / 2, z]);
        g.add(col);
        bx(m.steel, 0.5, 0.06, 0.5, side * (G.EDGE + 0.35), 0.03, z);
        OB().push([side * (G.EDGE + 0.35), z, 0.45]);
      }
      // קורת היקף שעליה יושבות הקשתות
      bx(m.steel, 0.4, 0.45, LZ, side * (G.X - 0.2), G.EAVE + 0.2, CZ);
    });

    // הגג: קשתות פלדה כל 4 מטר, מרישים לאורך, וזכוכית מקושתת
    const half = G.X, R = (half * half + G.RISE * G.RISE) / (2 * G.RISE), cy = G.EAVE + G.RISE - R, A = Math.asin(half / R);
    const N = 14, pt = (i) => { const f = -A + (2 * A * i) / N; return [R * Math.sin(f), cy + R * Math.cos(f)]; };
    for (let z = G.Z0; z <= G.Z1 + 0.01; z += G.BAY) {
      for (let i = 0; i < N; i++) {
        const [x0, y0] = pt(i), [x1, y1] = pt(i + 1);
        const L = Math.hypot(x1 - x0, y1 - y0);
        bx(m.steel, L + 0.03, 0.34, 0.14, (x0 + x1) / 2, (y0 + y1) / 2, z, 0, 0, Math.atan2(y1 - y0, x1 - x0));
        // מסבך: מוט פנימי דק
        const k = 0.42;
        bx(m.steel, L + 0.03, 0.05, 0.05, (x0 + x1) / 2 * (1 - 0.015), (y0 + y1) / 2 - k, z, 0, 0, Math.atan2(y1 - y0, x1 - x0));
      }
    }
    for (let i = 1; i < N; i++) { const [x, y] = pt(i); bx(m.steel, 0.09, 0.12, LZ, x, y + 0.08, CZ); }
    const roof = new THREE.CylinderGeometry(R, R, LZ, 64, 1, true, Math.PI - A, 2 * A);
    const glassRoof = mesh(roof, m.glass, [0, cy, CZ], [Math.PI / 2, 0, 0], false);
    glassRoof.position.y = cy + 0.22;
    g.add(glassRoof);

    // קיר חנות הדגל בקצה (z = Z0) עם שלט S.Y גדול
    bx(m.dark, 2 * G.X, G.EAVE, 0.3, 0, G.EAVE / 2, G.Z0 - 0.15);
    const lun = new THREE.Shape();
    lun.moveTo(-half, 0); for (let i = 0; i <= N; i++) { const [x, y] = pt(i); lun.lineTo(x, y - G.EAVE); } lun.lineTo(half, 0);
    g.add(mesh(new THREE.ShapeGeometry(lun), m.glass, [0, G.EAVE, G.Z0], null, false));
    const sign = mesh(new THREE.PlaneGeometry(15, 3.5), new THREE.MeshBasicMaterial({ map: flagshipSign(), toneMapped: false }), [0, 6.45, G.Z0 + 0.02], null, false);
    g.add(sign);
    bx(m.led, 15.4, 0.05, 0.05, 0, 4.62, G.Z0 + 0.05);
    bx(new THREE.MeshBasicMaterial({ color: '#1e6bff', toneMapped: false }), 2 * G.X, 0.12, 0.04, 0, 4.48, G.Z0 + 0.05);

    // קיר הכניסה מזכוכית (z = Z1), עם פתח במרכז
    for (let x = -G.X; x <= G.X + 0.01; x += 1.5) if (Math.abs(x) > 2.3 || Math.abs(x) < 0.01) bx(m.steel, 0.1, Math.abs(x) < 2.4 ? G.EAVE - 4.2 : G.EAVE, 0.14, x, Math.abs(x) < 2.4 ? 4.2 + (G.EAVE - 4.2) / 2 : G.EAVE / 2, G.Z1);
    [4.2, G.EAVE].forEach((y) => bx(m.steel, 2 * G.X, 0.14, 0.16, 0, y, G.Z1));
    [-1, 1].forEach((s) => g.add(mesh(new THREE.PlaneGeometry(G.X - 2.4, G.EAVE), m.glass, [s * (2.4 + (G.X - 2.4) / 2), G.EAVE / 2, G.Z1], null, false)));
    g.add(mesh(new THREE.PlaneGeometry(4.8, G.EAVE - 4.2), m.glass, [0, 4.2 + (G.EAVE - 4.2) / 2, G.Z1], null, false));
    g.add(mesh(new THREE.ShapeGeometry(lun), m.glass, [0, G.EAVE, G.Z1], null, false));

    // שלטים תלויים מעל המעבר (פונים אל מי שנכנס)
    const hang = (z, title, sub) => {
      const s = mesh(new THREE.PlaneGeometry(4.6, 1.2), new THREE.MeshBasicMaterial({ map: hangSign(title, sub), toneMapped: false, side: THREE.DoubleSide }), [0, 5.3, z], null, false);
      g.add(s);
      bx(m.dark, 4.7, 1.3, 0.06, 0, 5.3, z - 0.04);
      [-1.9, 1.9].forEach((x) => bx(m.chrome, 0.015, 6.6, 0.015, x, 5.9 + 3.3, z - 0.04));
    };
    // בלי שלטים תלויים מעל המעבר: מהכניסה רואים שלט אחד ברור – חנות הדגל בקצה – ואת שלטי הבסטות
    void hang;

    // אזור הכניסה: עציצים עם עצי זית, ספסלי עץ ועמדת מדריך
    const tree = (x, z) => {
      bx(m.wood, 1.5, 0.6, 1.5, x, 0.3, z); bx(m.steel, 1.56, 0.05, 1.56, x, 0.62, z); bx(m.soil, 1.4, 0.04, 1.4, x, 0.6, z);
      g.add(mesh(new THREE.CylinderGeometry(0.07, 0.11, 2.2, 10), new THREE.MeshStandardMaterial({ color: '#6a5a48', roughness: 1 }), [x, 1.7, z]));
      const geo = new THREE.IcosahedronGeometry(0.55, 1);
      [[0, 2.85, 0, 1], [0.45, 2.6, 0.2, 0.8], [-0.4, 2.65, -0.25, 0.85], [0.1, 2.5, -0.45, 0.75], [-0.25, 3.15, 0.3, 0.7], [0.3, 3.1, -0.2, 0.65]].forEach(([dx, y, dz, s]) => {
        const c = mesh(geo, m.leaf, [x + dx, y, z + dz]); c.scale.setScalar(s); g.add(c);
      });
      OB().push([x, z, 1.15]);
    };
    const bench = (x, z, ry) => {
      const b = new THREE.Group(); b.position.set(x, 0, z); b.rotation.y = ry;
      const top = mesh(new THREE.BoxGeometry(2.0, 0.07, 0.5), m.wood, [0, 0.46, 0]); b.add(top);
      [-0.8, 0.8].forEach((lx) => b.add(mesh(new THREE.BoxGeometry(0.06, 0.43, 0.46), m.steel, [lx, 0.215, 0])));
      g.add(b);
      OB().push([x, z, 0.85]);
    };
    tree(-6.4, 27.4);
    bench(-6.4, 25.2, 0);
    // עמדת מדריך (לחיצה פותחת את מדריך המתחם)
    const TOT = { x: -6.6, z: 31.2, ry: Math.PI / 4 }; // בצד שמאל, באלכסון אל הנכנסים – לא באמצע הנוף
    bx(m.dark, 0.9, 2.1, 0.22, TOT.x, 1.05, TOT.z, 0, TOT.ry, 0);
    const dirTex = canvasTex(360, 840, (x, Wd, H) => {
      x.fillStyle = '#10141d'; x.fillRect(0, 0, Wd, H);
      x.fillStyle = '#ffd21f'; x.fillRect(0, 0, Wd, 120);
      x.direction = 'rtl'; x.textAlign = 'center'; x.textBaseline = 'middle';
      x.fillStyle = '#10141d'; x.font = `800 52px ${FONT}`; x.fillText('מדריך הקניון', Wd / 2, 62);
      x.fillStyle = '#ffffff'; x.font = `500 34px ${FONT}`;
      ['חנות הדגל S.Y ↑', 'עמדות הדגמה ↑', 'בסטות ← →', 'מדרגות נעות לקומה 1 ←', 'קופה: בסל הקניות'].forEach((t, i) => x.fillText(t, Wd / 2, 200 + i * 88));
      x.fillStyle = '#ffd21f'; x.font = `700 36px ${FONT}`; x.fillText('לחצו לרשימת החנויות', Wd / 2, H - 80);
    });
    g.add(mesh(new THREE.PlaneGeometry(0.8, 1.86), new THREE.MeshBasicMaterial({ map: dirTex, toneMapped: false }), [TOT.x + Math.sin(TOT.ry) * 0.12, 1.07, TOT.z + Math.cos(TOT.ry) * 0.12], [0, TOT.ry, 0], false));
    OB().push([TOT.x, TOT.z, 0.7]);
    escalators(g, m);

    // אור ממוקד: "בריכות" אור חם על הרצפה מול כל בסטה, ומעל המשאית
    const glow = glowTex();
    const pool = new THREE.MeshBasicMaterial({ map: glow, transparent: true, opacity: 0.22, depthWrite: false, blending: THREE.AdditiveBlending, toneMapped: false });
    const pools = [];
    ['F1', 'F2', 'F3', 'L1', 'L2', 'L3', 'L4', 'R1', 'R2', 'R3', 'R4'].forEach((id) => {
      const p = SM().slotPose(id);
      pools.push([p.x + Math.sin(p.ry) * 0.9, p.z + Math.cos(p.ry) * 0.9, 3.2]);
    });
    pools.push([0, 4.6, 6]);
    pools.forEach(([x, z, s]) => g.add(mesh(new THREE.PlaneGeometry(s, s), pool, [x, 0.012, z], [-Math.PI / 2, 0, 0], false)));

    flush(g);
    root.object3D.add(g);
    return g;
  }

  /* ---------- מדרגות נעות לקומה 1 (צד ימין של הכניסה) ----------
   * שתי מדרגות צמודות: עלייה (x=7.1) וירידה (x=8.1), מ-z=32.2 בקרקע עד z=24 בגובה המרפסת,
   * עם רציפים שטוחים בקצוות, מעקי זכוכית, מאחזי יד שחורים ומדרגות שזזות */
  const ESC = { up: 7.1, down: 8.1, w: 0.9, zb: 32.2, zt: 24.0, flat: 1.0 };
  ESC.rise = G.DECK; ESC.run = ESC.zb - ESC.zt; ESC.ang = Math.atan2(ESC.rise, ESC.run); ESC.len = Math.hypot(ESC.rise, ESC.run);
  const escY = (z) => (z >= ESC.zb ? 0 : z <= ESC.zt ? ESC.rise : ((ESC.zb - z) / ESC.run) * ESC.rise);
  const stepTex = [];
  function escalators(g, m) {
    const mkStep = () => { const t = canvasTex(64, 256, (x, Wd, H) => { x.fillStyle = '#5b6069'; x.fillRect(0, 0, Wd, H); for (let y = 0; y < H; y += 32) { x.fillStyle = '#3a3e45'; x.fillRect(0, y, Wd, 5); x.fillStyle = '#7a8089'; x.fillRect(0, y + 5, Wd, 2); } for (let xx = 2; xx < Wd; xx += 6) { x.fillStyle = 'rgba(0,0,0,0.25)'; x.fillRect(xx, 0, 1.5, H); } }); t.wrapS = t.wrapT = THREE.RepeatWrapping; t.repeat.set(1, ESC.len / 3.2); stepTex.push(t); return t; };
    const rubber = new THREE.MeshStandardMaterial({ color: '#16181c', roughness: 0.5 });
    const side = new THREE.MeshStandardMaterial({ color: '#c3c7cd', roughness: 0.3, metalness: 0.85 });
    const midZ = (ESC.zb + ESC.zt) / 2, midY = ESC.rise / 2;
    [ESC.up, ESC.down].forEach((x, k) => {
      const steps = new THREE.MeshStandardMaterial({ map: mkStep(), roughness: 0.55, metalness: 0.6 });
      steps.userData.dir = k ? -1 : 1;
      // מסלול משופע + רציפים
      const ramp = mesh(new THREE.BoxGeometry(ESC.w - 0.1, 0.06, ESC.len), steps, [x, midY + 0.04, midZ], [ESC.ang, 0, 0]); g.add(ramp);
      [[ESC.zb + ESC.flat / 2, 0.03], [ESC.zt - ESC.flat / 2, ESC.rise + 0.03]].forEach(([z, y]) => bx(m.chrome, ESC.w - 0.1, 0.05, ESC.flat, x, y, z));
      // גוף המדרגות (פלדה מוברשת) מתחת למסלול
      g.add(mesh(new THREE.BoxGeometry(ESC.w + 0.1, 0.9, ESC.len), side, [x, midY - 0.45, midZ], [ESC.ang, 0, 0]));
      // מעקי זכוכית ומאחזי יד
      [-1, 1].forEach((sd) => {
        const gx = x + sd * (ESC.w / 2);
        g.add(mesh(new THREE.BoxGeometry(0.012, 0.9, ESC.len), m.rail, [gx, midY + 0.55, midZ], [ESC.ang, 0, 0], false));
        g.add(mesh(new THREE.BoxGeometry(0.07, 0.06, ESC.len + 0.2), rubber, [gx, midY + 1.02, midZ], [ESC.ang, 0, 0]));
        bx(rubber, 0.07, 0.06, ESC.flat, gx, 1.02, ESC.zb + ESC.flat / 2);
        bx(rubber, 0.07, 0.06, ESC.flat, gx, ESC.rise + 1.02, ESC.zt - ESC.flat / 2);
        bx(m.chrome, 0.05, 1.0, ESC.flat, gx, 0.5, ESC.zb + ESC.flat / 2);
      });
      for (let z = ESC.zt + 0.6; z < ESC.zb - 0.3; z += 0.9) OB().push([x, z, 0.65]);
      OB().push([x, ESC.zb + 0.2, 0.3]);
    });
    // רציף עליון שמחבר אל מרפסת הגלריה, ועמוד תמיכה
    bx(m.white, 2.3, 0.42, 1.6, 7.6, G.DECK - 0.21, ESC.zt - 0.8);
    bx(m.chrome, 0.05, 1.05, 1.6, 6.5, G.DECK + 0.55, ESC.zt - 0.8);
    g.add(mesh(new THREE.CylinderGeometry(0.14, 0.14, G.DECK - 0.42, 16), m.steel, [7.6, (G.DECK - 0.42) / 2, ESC.zt - 0.8]));
    OB().push([7.6, ESC.zt - 0.8, 0.4]);
    // שלט קטן וברור בתחתית: לאן זה מוביל
    const sign = canvasTex(700, 300, (x, Wd, H) => {
      x.fillStyle = '#10141d'; x.fillRect(0, 0, Wd, H); x.fillStyle = '#ffd21f'; x.fillRect(0, H - 18, Wd, 18);
      x.direction = 'rtl'; x.textAlign = 'center'; x.textBaseline = 'middle';
      x.fillStyle = '#ffd21f'; x.font = `900 96px ${FONT}`; x.fillText('↑ קומה 1', Wd / 2, 100);
      x.fillStyle = '#ffffff'; x.font = `500 46px ${FONT}`; x.fillText('מדרגות נעות · 12 בסטות', Wd / 2, 205);
    });
    const sm = new THREE.MeshBasicMaterial({ map: sign, toneMapped: false });
    g.add(mesh(new THREE.PlaneGeometry(1.4, 0.6), sm, [ESC.up - 0.95, 2.05, ESC.zb + 0.9], [0, -0.35, 0], false));
    bx(m.steel, 0.06, 1.8, 0.06, ESC.up - 0.95, 0.9, ESC.zb + 0.86);
    OB().push([ESC.up - 0.95, ESC.zb + 0.86, 0.3]);
  }
  // נסיעה במדרגות: המצלמה עולה לאורך המדרגה עד הרציף העליון (כ-5 שניות), ואז מעבר רך לקומה 1
  function escalate() {
    const rig = $('#rig'), walker = rig.components.walker, o = rig.object3D;
    const cam = $('#camera').object3D, lc = $('#camera').components['look-controls'];
    o.position.x = ESC.up; o.position.z = ESC.zb + 0.5; cam.position.x = 0; cam.position.z = 0;
    walker.flying = true;
    if (lc) { lc.yawObject.rotation.y = 0; lc.pitchObject.rotation.x = 0.12; }
    const z0 = o.position.z, z1 = ESC.zt - 0.6, dur = 5200;
    return new Promise((res) => {
      const t0 = performance.now();
      const step = () => {
        const k = Math.min(1, (performance.now() - t0) / dur);
        const e = k < 0.08 ? k * k / 0.16 : k > 0.92 ? 1 - (1 - k) * (1 - k) / 0.16 - 0.0 : k; // התחלה וסוף רכים
        o.position.z = z0 + (z1 - z0) * Math.min(1, Math.max(0, e));
        walker.rideY = escY(o.position.z);
        if (k < 1) requestAnimationFrame(step); else res();
      };
      requestAnimationFrame(step);
    });
  }

  /* ---------- אור: שמש נמוכה דרך הגג, שמיים, השתקפויות ואלומות ---------- */
  function lighting(sceneEl, root) {
    const scene = sceneEl.object3D;
    scene.fog = new THREE.Fog('#efe3cf', 34, 160);
    scene.background = new THREE.Color('#bcd6ef');
    TL.load('assets/sky/sky.webp', (t) => {
      t.mapping = THREE.EquirectangularReflectionMapping;
      if ('colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace;
      scene.background = t;
    });
    TL.load('assets/sky/plaza-env.webp', (t) => {
      t.mapping = THREE.EquirectangularReflectionMapping;
      if ('colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace;
      const pm = new THREE.PMREMGenerator(sceneEl.renderer);
      scene.environment = pm.fromEquirectangular(t).texture;
      scene.environmentIntensity = 0.7;
      pm.dispose();
    });
    const target = document.createElement('a-entity');
    target.id = 'sun-target'; target.setAttribute('position', '0 0 12');
    sceneEl.appendChild(target);
    const sun = $('#sun');
    if (sun) {
      const p = SUN_DIR.clone().multiplyScalar(48).add(new THREE.Vector3(0, 0, 12));
      sun.setAttribute('position', `${p.x} ${p.y} ${p.z}`);
      sun.setAttribute('light', {
        color: '#ffd9a6', intensity: 3.1, target: '#sun-target', shadowRadius: 1.5,
        shadowCameraLeft: -26, shadowCameraRight: 26, shadowCameraTop: 26, shadowCameraBottom: -26, shadowCameraNear: 10, shadowCameraFar: 95,
        shadowMapWidth: LOW ? 2048 : 4096, shadowMapHeight: LOW ? 2048 : 4096, shadowBias: -0.0003,
      });
    }
    // A-Frame מדליק את מפת הצללים רק דרך רכיב shadow – כאן מדליקים ישירות (הצללים נקבעים על האובייקטים עצמם)
    if (sceneEl.systems.shadow) sceneEl.systems.shadow.setShadowMapEnabled(true);
    sceneEl.addEventListener('enter-vr', () => { if (LOW || /OculusBrowser|Quest/i.test(navigator.userAgent)) sceneEl.renderer.shadowMap.autoUpdate = false; });
    sceneEl.addEventListener('exit-vr', () => { sceneEl.renderer.shadowMap.autoUpdate = true; });
    const hemi = document.querySelector('a-entity[light^="type: hemisphere"]');
    if (hemi) hemi.setAttribute('light', { color: '#e8eefa', groundColor: '#cdb38f', intensity: 1.35 });
    // תאורה ממוקדת על חנות הדגל
    [-4.5, 4.5].forEach((x) => {
      const s = new THREE.SpotLight('#fff1dc', 70, 22, 0.42, 0.7, 1.6);
      s.position.set(x, 8.2, 8); s.target.position.set(x * 0.3, 1.4, 0);
      scene.add(s, s.target);
    });

    // אלומות אור באוויר (במקביל לכיוון השמש) וחלקיקי אבק
    const g = new THREE.Group();
    const smat = new THREE.MeshBasicMaterial({ map: shaftTex(), transparent: true, opacity: 0.075, depthWrite: false, blending: THREE.AdditiveBlending, side: THREE.DoubleSide, fog: false, toneMapped: false });
    const axis = SUN_DIR.clone();
    const side = new THREE.Vector3().crossVectors(axis, new THREE.Vector3(0, 0, 1)).normalize();
    const side2 = new THREE.Vector3().crossVectors(axis, side).normalize();
    [[-3.5, 2], [2.5, 6], [-1, 14], [4.5, 18], [-4.5, 22], [1.5, 26]].forEach(([fx, fz], i) => {
      const len = 13 / axis.y;
      const mid = new THREE.Vector3(fx, 0.2, fz).addScaledVector(axis, len / 2);
      [side, side2].forEach((s) => {
        const pl = new THREE.Mesh(new THREE.PlaneGeometry(1.4 + (i % 3) * 0.5, len), smat);
        const n = new THREE.Vector3().crossVectors(s, axis).normalize();
        pl.quaternion.setFromRotationMatrix(new THREE.Matrix4().makeBasis(s, axis, n));
        pl.position.copy(mid); pl.renderOrder = 2;
        g.add(pl);
      });
    });
    let dust = null;
    if (!LOW) {
      const n = 260, pos = new Float32Array(n * 3);
      for (let i = 0; i < n; i++) { pos[i * 3] = (Math.random() - 0.5) * 16; pos[i * 3 + 1] = 0.4 + Math.random() * 4.2; pos[i * 3 + 2] = Math.random() * 30; }
      const geo = new THREE.BufferGeometry(); geo.setAttribute('position', new THREE.BufferAttribute(pos, 3));
      dust = new THREE.Points(geo, new THREE.PointsMaterial({ color: '#fff0d8', size: 0.02, transparent: true, opacity: 0.4, depthWrite: false, blending: THREE.AdditiveBlending, toneMapped: false }));
      g.add(dust);
    }
    root.object3D.add(g);
    return dust;
  }

  /* ---------- "מה יש כאן": תווית כשמתקרבים לבסטה ---------- */
  const Near = {
    el: null, cur: null, t: 0,
    init() {
      const el = h('div'); el.id = 'near-chip'; el.hidden = true; el.setAttribute('role', 'status'); el.setAttribute('aria-live', 'polite');
      document.body.append(el); this.el = el;
      document.addEventListener('keydown', (e) => {
        if ((e.key === 'e' || e.key === 'E' || e.key === 'ה') && this.cur && !this.el.hidden && !/INPUT|TEXTAREA/.test(document.activeElement.tagName)) { e.preventDefault(); this.cur.act(); }
      });
    },
    spots() {
      const data = SM() && SM().Mall.data;
      const list = [{ key: 'esc', name: 'מדרגות נעות לקומה 1', sub: 'עוד 12 בסטות בקומה העליונה', color: '#ffd21f', x: 5.9, z: 32.6, r: 2.0, label: 'עלייה לקומה 1', act: () => V().Nav.go('floor1') }, { key: 'truck', name: 'חנות הדגל S.Y Phone Truck', sub: 'טלפונים · טאבלטים · שעונים · אביזרים · מעבדה ניידת', color: '#ffd21f', x: 0, z: 4.4, r: 2.6, label: 'לקטלוג חנות הדגל', act: () => Catalog.truck() }];
      (data ? data.slots : []).forEach((s) => {
        const p = SM().slotPose(s.id);
        const st = s.status === 'open' ? s.store : null;
        list.push({
          key: s.id, name: st ? st.name : 'מקום פנוי להשכרה', sub: st ? `${st.tagline || ''} · ${st.products.length} מוצרים` : 'פתחו כאן בסטה במנוי חודשי',
          demo: !!(st && st.demo), color: st ? st.color : '#ffd21f',
          x: p.x + Math.sin(p.ry) * 1.9, z: p.z + Math.cos(p.ry) * 1.9, r: 2.2,
          label: st ? 'פתיחת הבסטה' : 'פרטים על השכרה',
          act: () => (st ? Catalog.open(s) : SM().Rent.open()),
        });
      });
      return list;
    },
    tick(dt) {
      this.t += dt; if (this.t < 0.2) return; this.t = 0;
      const busy = !$('#mall-sheet').hidden || !$('#mall-dir').hidden || !$('#checkout').hidden || (V() && V().inVR()) || !document.body.classList.contains('store-ready') || ($('#intro') && !$('#intro').hidden);
      const c = new THREE.Vector3(); $('#camera').object3D.getWorldPosition(c);
      let best = null, bd = 1e9;
      if (!busy) this.spots().forEach((s) => { const d = Math.hypot(c.x - s.x, c.z - s.z); if (d < s.r && d < bd) { bd = d; best = s; } });
      if (!best) { if (!this.el.hidden) { this.el.hidden = true; this.cur = null; } return; }
      if (this.cur && this.cur.key === best.key && !this.el.hidden) return;
      this.cur = best;
      const el = this.el; el.innerHTML = '';
      const dot = h('i'); dot.style.background = best.color;
      const txt = h('span', 'nc-txt'); txt.append(h('b', null, best.name), h('small', null, best.sub));
      if (best.demo) txt.querySelector('b').append(h('em', 'nc-demo', 'הדגמה'));
      const btn = h('button', 'nc-go'); btn.type = 'button'; btn.append(document.createTextNode(best.label), h('kbd', null, 'E'));
      btn.addEventListener('click', () => best.act());
      el.append(dot, txt, btn);
      el.hidden = false;
    },
  };

  /* ---------- קטלוג בסטה: כל המוצרים, מחיר, זמינות והוספה לסל. סגירה מחזירה לאותה נקודה ---------- */
  const Catalog = {
    saved: null,
    save() {
      const lc = $('#camera').components['look-controls'];
      const c = new THREE.Vector3(); $('#camera').object3D.getWorldPosition(c);
      this.saved = { x: c.x, z: c.z, yaw: lc ? lc.yawObject.rotation.y : 0, pitch: lc ? lc.pitchObject.rotation.x : 0 };
    },
    restore() {
      const s = this.saved; this.saved = null;
      if (!s || !V() || V().inVR()) return;
      const c = new THREE.Vector3(); $('#camera').object3D.getWorldPosition(c);
      const lc = $('#camera').components['look-controls'];
      if (Math.hypot(c.x - s.x, c.z - s.z) > 0.3) V().Nav.go(s);
      else if (lc) { lc.yawObject.rotation.y = s.yaw; lc.pitchObject.rotation.x = s.pitch; }
    },
    truck() { this.save(); V().Catalog.open(); },
    open(slot) {
      const st = slot.store; if (!st) return;
      if (!this.saved) this.save();
      const el = $('#mall-sheet'); el.innerHTML = ''; el.classList.add('stall-cat');
      const close = h('button', 'drawer-x', '×'); close.type = 'button'; close.setAttribute('aria-label', 'סגירה וחזרה לקניון'); close.addEventListener('click', () => this.close());
      const eyebrow = h('p', 'ms-store'); const dot = h('i'); dot.style.background = st.color; eyebrow.append(dot, document.createTextNode(slot.id[0] === 'F' ? ' חנות הדגל S.Y · עמדת הדגמה' : ' S.Y MALL · בסטה'));
      el.append(close, eyebrow, h('h2', null, st.name));
      if (st.tagline) el.append(h('p', 'ms-desc', st.tagline));
      if (st.demo) el.append(h('p', 'ms-demo', 'חנות לדוגמה: אפשר להוסיף לסל ולעבור את כל תהליך ההזמנה – ההזמנה היא הדגמה בלבד, בלי חיוב.'));
      const list = h('div', 'sc-list');
      st.products.forEach((sp) => {
        const p = SM().Mall.product(sp.id) || sp;
        const row = h('div', 'sc-item');
        const pic = h('div', 'sc-pic'); pic.style.setProperty('--c', st.color);
        if (p.image) { const im = h('img'); im.src = p.image; im.alt = p.name; pic.append(im); } else pic.textContent = p.emoji || '🛍️';
        const info = h('div', 'sc-info');
        info.append(h('b', null, p.name), h('span', 'sc-price', fmt(p.price)), h('small', 'sc-stock', '✓ במלאי'));
        const add = h('button', 'sc-add', 'הוספה לסל'); add.type = 'button';
        add.setAttribute('aria-label', `הוספה לסל: ${p.name}`);
        add.addEventListener('click', () => {
          V().Cart.add(p, null, 1);
          V().toast(`נוסף לסל: ${p.name}`);
          add.textContent = '✓ נוסף'; setTimeout(() => { add.textContent = 'הוספה לסל'; }, 1400);
          cartBtn.textContent = `לסל הקניות (${V().Cart.count()}) · ${fmt(V().Cart.total())}`; cartBtn.hidden = false;
        });
        const one = () => { el.classList.remove('stall-cat'); SM().Sheet.open(p.id); };
        pic.addEventListener('click', one);
        info.querySelector('b').addEventListener('click', one);
        row.append(pic, info, add);
        list.append(row);
      });
      const cartBtn = h('button', 'ms-add sc-cart'); cartBtn.type = 'button';
      cartBtn.addEventListener('click', () => { this.close(true); V().openCart(); });
      const n = V().Cart.count();
      cartBtn.textContent = `לסל הקניות (${n}) · ${fmt(V().Cart.total())}`; cartBtn.hidden = !n;
      const back = h('button', 'sc-back', 'חזרה לקניון'); back.type = 'button'; back.addEventListener('click', () => this.close());
      el.append(list, cartBtn, back, h('p', 'ms-note', 'כל הבסטות והחנויות בסל אחד · משלוח עד הבית'));
      if (V().Sheet) V().Sheet.close();
      el.hidden = false; document.body.classList.add('sheet-open');
      close.focus();
    },
    close(keepPlace) {
      const el = $('#mall-sheet'); el.hidden = true; el.classList.remove('stall-cat');
      document.body.classList.remove('sheet-open');
      if (keepPlace) this.saved = null; else this.restore();
    },
  };

  /* ---------- הזמנה לדוגמה: כשיש בסל מוצרי הדגמה או שהתשלום לא מחובר בשרת ---------- */
  function patchCheckout() {
    const C = V().Checkout, Cart = V().Cart;
    const pay = C.pay.bind(C);
    const demoPay = (msg) => {
      $('#co-delivery').hidden = true; $('#co-pay').hidden = false;
      $('#co-address').textContent = V().Delivery.summary();
      const box = $('#paypal-buttons'); box.innerHTML = '';
      const b = h('button', 'btn btn-primary co-demo-pay', `אישור הזמנה לדוגמה · ${fmt(Cart.grandTotal())}`); b.type = 'button';
      b.addEventListener('click', () => {
        C.success({ orderId: `DEMO-${Date.now().toString(36).toUpperCase()}`, amount: { value: Cart.grandTotal() } });
        const done = $('#co-done'); done.querySelectorAll('.co-demo-note').forEach((n) => n.remove());
        done.insertBefore(h('p', 'co-demo-note', 'זו הייתה הזמנה לדוגמה: לא בוצע חיוב ולא יישלח משלוח. כך ייראה התהליך ללקוחות אמיתיים.'), done.children[1] || null);
      });
      box.append(h('p', 'co-demo-note', msg), b);
      C.status('');
    };
    C.pay = function () {
      if (Cart.lines().some((l) => l.product.demo)) return demoPay('בסל יש מוצרים מחנויות לדוגמה, ולכן זו הזמנת הדגמה: לא יתבצע חיוב ולא יישלח משלוח.');
      C.status('טוען את התשלום…');
      return C.loadPayPal().then(() => pay(), () => demoPay('התשלום עדיין לא מחובר בשרת הזה, ולכן ממשיכים בהזמנה לדוגמה: לא יתבצע חיוב.'));
    };
    // סגירת חלונות בסטה/מוצר מחזירה את המבקר לנקודה שבה עמד
    const sheetClose = SM().Sheet.close.bind(SM().Sheet);
    SM().Sheet.close = () => { const wasCat = $('#mall-sheet').classList.contains('stall-cat'); sheetClose(); if (!wasCat) Catalog.restore(); };
    const catClose = V().Catalog.close.bind(V().Catalog);
    V().Catalog.close = () => { catClose(); Catalog.restore(); };
  }

  AFRAME.registerComponent('galleria', {
    init() {
      const sceneEl = this.el.sceneEl;
      const rig = $('#rig');
      rig.setAttribute('position', `${ENTRY.x} 0 ${ENTRY.z}`);
      rig.setAttribute('thumbstick-move', { minX: -G.X + 0.6, maxX: G.X - 0.6, minZ: -66, maxZ: G.Z1 - 0.6 });
      const go = () => {
        // &blockout=1: נפחי ה-Blockout מבלנדר (blender/sy_galleria_blockout.py) במקום הגימור – לבדיקת התמצאות
        if (/[?&]blockout=1\b/.test(location.search) && THREE.GLTFLoader) {
          new THREE.GLTFLoader().load('assets/models/mall/galleria_blockout.glb', (gl) => { gl.scene.traverse((o) => { if (o.isMesh) o.castShadow = o.receiveShadow = true; }); this.el.object3D.add(gl.scene); });
        } else build(this.el);
        this.dust = lighting(sceneEl, this.el);
        sceneEl.addEventListener('enter-vr', () => { if (this.dust) this.dust.visible = false; });
        sceneEl.addEventListener('exit-vr', () => { if (this.dust) this.dust.visible = true; });
      };
      // הבסטות צריכות את המיקומים מ-StoreMall, שנטען לפני הקובץ הזה
      if (sceneEl.renderer) go(); else sceneEl.addEventListener('renderstart', go, { once: true });
      Near.init();
      const wait = setInterval(() => {
        if (V() && SM() && SM().Mall.data && document.body.classList.contains('store-ready')) { clearInterval(wait); patchCheckout(); this.ready = true; }
      }, 300);
      document.addEventListener('keydown', (e) => { if (e.key === 'Escape' && $('#mall-sheet').classList.contains('stall-cat') && !$('#mall-sheet').hidden) Catalog.close(); });
    },
    tick(t, dt) {
      const s = Math.min(dt, 50) / 1000;
      if (this.ready) Near.tick(s);
      stepTex.forEach((tx, i) => { tx.offset.y = (tx.offset.y + s * 0.5 * (i ? -1 : 1)) % 1; });
      if (this.dust && this.dust.visible) { this.dust.rotation.y = Math.sin(t / 9000) * 0.02; this.dust.position.y = Math.sin(t / 4000) * 0.08; }
    },
  });

  window.StoreGalleria = { G, ENTRY, Near, Catalog, ESC, escY, escalate };
})();
