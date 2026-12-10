/* S.Y Mall – קומה 1: אולם בסטות סגור (מודל מבלנדר עם תאורה אפויה), מעליות מהרחבה ואליה,
 * הליכה בתוך האולם, קונים שמסתובבים בין הבסטות, ומעבר בין הקומות עם "נסיעה במעלית" */
(function () {
  const $ = (s) => document.querySelector(s);
  const HALL = { x: 0, z: -60, lx: 15, lz: 6, h: 5 };
  const GAL = window.StoreWorld && window.StoreWorld.galleria;
  // מעלית ברחבה, בסוף רחוב הבסטות (בקניון המקורה: בקיר הימני, בין עמדות חנות הדגל לבסטות)
  // בקניון המקורה אין מעלית: מדרגות נעות בצד ימין של הכניסה עולות לקומה 1 (js/galleria.js)
  const LIFT_UP = GAL ? { x: 7.1, z: 33.0 } : { x: 13.9, z: 8.1 };
  const ARRIVE = {
    0: GAL ? { x: 5.4, z: 31.6, yaw: 0.25, pitch: 0.02 } : { x: LIFT_UP.x - 1.5, z: LIFT_UP.z, yaw: Math.PI / 2, pitch: 0.02 }, // יוצאים ומסתכלים לאורך הרחוב
    1: { x: -12.3, z: -60, yaw: -Math.PI / 2, pitch: 0.0 },    // יוצאים לאולם ומסתכלים לאורכו
  };
  const floorOf = (z) => (z < -40 ? 1 : 0);
  const inHall = (x, z) => Math.abs(x - HALL.x) < HALL.lx - 0.55 && Math.abs(z - HALL.z) < HALL.lz - 0.6;

  function canvasTex(w, hgt, draw) {
    const c = document.createElement('canvas'); c.width = w; c.height = hgt;
    draw(c.getContext('2d'), w, hgt);
    const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; t.anisotropy = 8;
    return t;
  }
  const FONT = '"Heebo", "Segoe UI", Arial, sans-serif';
  function signTex(title, sub, arrow) {
    return canvasTex(1024, 320, (x, W, H) => {
      x.fillStyle = '#10151f'; x.fillRect(0, 0, W, H);
      x.fillStyle = '#ffd21f'; x.fillRect(0, H - 14, W, 14);
      x.direction = 'rtl'; x.textAlign = 'right'; x.fillStyle = '#fff';
      x.font = `900 118px ${FONT}`; x.fillText(title, W - 60, 150);
      x.fillStyle = '#c9d2e3'; x.font = `500 58px ${FONT}`; x.fillText(sub, W - 60, 250);
      if (arrow) { x.textAlign = 'left'; x.fillStyle = '#ffd21f'; x.font = `900 170px ${FONT}`; x.fillText(arrow, 50, 200); }
    });
  }
  function wallTex() {
    return canvasTex(1024, 1024, (x, W, H) => {
      x.clearRect(0, 0, W, H);
      const B = window.StoreBrand;
      if (B && B.drawBadge) { try { B.drawBadge(x, W / 2, 330, 250); } catch (e) { /* בלי לוגו */ } }
      x.direction = 'rtl'; x.textAlign = 'center'; x.fillStyle = '#ffffff';
      x.shadowColor = 'rgba(0,0,0,.45)'; x.shadowBlur = 18;
      x.font = `900 150px ${FONT}`; x.fillText('קומה 1', W / 2, 720);
      x.font = `500 66px ${FONT}`; x.fillStyle = '#ffe27a'; x.fillText('אולם הבסטות', W / 2, 820);
    });
  }

  /* ---------- מודל האולם ---------- */
  function loadHall(root) {
    const ph = new THREE.Group();
    root.add(ph);
    if (!THREE.GLTFLoader) return;
    new THREE.GLTFLoader().load('assets/models/mall/floor1.glb', (gltf) => {
      gltf.scene.traverse((o) => {
        if (!o.isMesh) return;
        const map = o.material.map;
        if (map) { map.anisotropy = 8; map.colorSpace = THREE.SRGBColorSpace; }
        o.material = new THREE.MeshBasicMaterial({ map, toneMapped: false });
        o.receiveShadow = false; o.castShadow = false;
      });
      gltf.scene.position.set(HALL.x, 0.004, HALL.z);
      root.add(gltf.scene);
    }, undefined, (e) => console.warn('floor1 model', e));
    // פסי האור בתקרה – זוהרים (לא אפויים, כדי שהבלום יתפוס אותם)
    const sky = new THREE.MeshBasicMaterial({ color: '#f4f8ff', toneMapped: false });
    [-3, 0, 3].forEach((dz) => {
      const s = new THREE.Mesh(new THREE.PlaneGeometry(2 * HALL.lx - 3, 0.7), sky);
      s.rotation.x = Math.PI / 2; s.position.set(HALL.x, HALL.h - 0.03, HALL.z + dz);
      root.add(s);
    });
    // שלט הקומה על קיר העץ
    const wall = new THREE.Mesh(new THREE.PlaneGeometry(3.4, 3.4), new THREE.MeshBasicMaterial({ map: wallTex(), transparent: true, toneMapped: false }));
    wall.position.set(HALL.x + HALL.lx - 0.16, 2.6, HALL.z); wall.rotation.y = -Math.PI / 2;
    root.add(wall);
    // שלט מעל המעליות
    const down = new THREE.Mesh(new THREE.PlaneGeometry(2.4, 0.75), new THREE.MeshBasicMaterial({ map: signTex('לרחבה', 'מעלית · קומת קרקע', '↓'), toneMapped: false }));
    down.position.set(HALL.x - HALL.lx + 0.1, 3.35, HALL.z); down.rotation.y = Math.PI / 2;
    root.add(down);
    // תאורה עדינה לדמויות בתוך האולם (המודל עצמו אפוי ולא מושפע)
    const pl = new THREE.PointLight('#fff3e2', 18, 26, 1.6); pl.position.set(HALL.x, 4.2, HALL.z); root.add(pl);
  }

  /* ---------- מעלית ברחבה ---------- */
  function liftBooth(root) {
    const g = new THREE.Group();
    g.position.set(LIFT_UP.x, 0, LIFT_UP.z); g.rotation.y = -Math.PI / 2; // פונה אל הרחוב (‎-x)
    const steel = new THREE.MeshStandardMaterial({ color: '#2a2f38', metalness: 0.7, roughness: 0.35 });
    const door = new THREE.MeshStandardMaterial({ color: '#b9bec6', metalness: 0.9, roughness: 0.22 });
    const glass = new THREE.MeshPhysicalMaterial({ color: '#cfe6ff', roughness: 0.05, transparent: true, opacity: 0.22, metalness: 0.1 });
    const box = (w, hh, d, m, x, y, z) => { const o = new THREE.Mesh(new THREE.BoxGeometry(w, hh, d), m); o.position.set(x, y, z); o.castShadow = true; o.receiveShadow = true; g.add(o); return o; };
    box(2.2, 0.08, 1.8, steel, 0, 0.04, -0.6);          // בסיס
    box(2.2, 0.2, 1.8, steel, 0, 3.0, -0.6);            // גג
    [-1.05, 1.05].forEach((x) => { box(0.1, 3.0, 0.1, steel, x, 1.5, 0.25); box(0.1, 3.0, 0.1, steel, x, 1.5, -1.45); });
    [-1.05, 1.05].forEach((x) => box(0.02, 2.85, 1.6, glass, x, 1.5, -0.6));
    box(2.0, 2.85, 0.04, glass, 0, 1.5, -1.45);
    box(2.0, 0.55, 0.12, steel, 0, 2.62, 0.25);         // משקוף
    box(0.62, 2.3, 0.04, door, -0.32, 1.2, 0.27);
    box(0.62, 2.3, 0.04, door, 0.32, 1.2, 0.27);
    box(0.08, 0.16, 0.04, door, 0.85, 1.2, 0.29);       // כפתור
    const sign = new THREE.Mesh(new THREE.PlaneGeometry(1.9, 0.6), new THREE.MeshBasicMaterial({ map: signTex('קומה 1', 'עוד 12 בסטות', '↑'), toneMapped: false }));
    sign.position.set(0, 2.62, 0.32); g.add(sign);
    // עמוד הכוונה גבוה שנראה מכל הרחוב
    const totem = new THREE.Mesh(new THREE.PlaneGeometry(1.5, 0.48), sign.material);
    totem.position.set(0, 3.45, 0.27); g.add(totem);
    root.add(g);
    (window.StorePlaza && window.StorePlaza.obstacles || []).push([LIFT_UP.x + 0.6, LIFT_UP.z, 1.0]);
    return g;
  }

  function hotspot(scene, pos, ry, w, hh, label, act) {
    const e = document.createElement('a-entity');
    e.setAttribute('geometry', `primitive: plane; width: ${w}; height: ${hh}`);
    e.setAttribute('material', 'opacity: 0; transparent: true; depthWrite: false');
    e.setAttribute('position', `${pos.x} ${pos.y} ${pos.z}`);
    e.setAttribute('rotation', `0 ${ry} 0`);
    e.setAttribute('aria-label', label);
    e.classList.add('clickable');
    e.addEventListener('click', act);
    scene.appendChild(e);
  }

  /* ---------- קונים באולם ---------- */
  const anims = [];
  function shoppers(root) {
    const C = window.StoreCharacters;
    if (!C || !C.person) return;
    const STOPS = [-8, -4.8, -1.6, 1.6, 4.8, 8];
    const list = [
      { avatar: 'Female_Adult_08', row: 'A', x0: -4.8 },
      { avatar: 'Male_Adult_09', row: 'B', x0: 1.6 },
      { avatar: 'Female_Adult_17', row: 'B', x0: -8 },
      { avatar: 'Male_Adult_16', row: 'A', x0: 8, pet: ['dog', '#d8a35d'] },
    ];
    list.forEach((pp, i) => {
      const p = C.person({ avatar: pp.avatar });
      const z = HALL.z + (pp.row === 'A' ? -1.55 : 1.55);
      p.object.position.set(pp.x0 + 0.3, 0.004, z);
      root.add(p.object);
      const petF = pp.pet && C.pet ? (() => { const pet = C.pet(pp.pet[0], pp.pet[1]); root.add(pet.object); return C.follower(pet, (v) => v.copy(p.object.position), { offset: 0.7 }); })() : null;
      let target = pp.x0, pause = 1.5 + i * 1.7, dir = i % 2 ? 1 : -1;
      const speed = 0.75 + (i % 3) * 0.12;
      const face = pp.row === 'A' ? Math.PI : 0;
      anims.push((dt) => {
        let v = 0;
        const o = p.object;
        if (pause > 0) {
          pause -= dt;
          o.rotation.y += Math.atan2(Math.sin(face - o.rotation.y), Math.cos(face - o.rotation.y)) * Math.min(1, dt * 3);
          if (pause <= 0) {
            const k = STOPS.indexOf(target);
            let n = k + dir; if (n < 0 || n >= STOPS.length) { dir = -dir; n = k + dir; }
            target = STOPS[n];
          }
        } else {
          const dx = target + 0.3 - o.position.x;
          if (Math.abs(dx) < 0.05) pause = 4 + Math.random() * 6;
          else {
            o.position.x += Math.sign(dx) * Math.min(Math.abs(dx), speed * dt); v = speed;
            const want = dx > 0 ? Math.PI / 2 : -Math.PI / 2;
            o.rotation.y += Math.atan2(Math.sin(want - o.rotation.y), Math.cos(want - o.rotation.y)) * Math.min(1, dt * 6);
          }
        }
        p.update(dt, v);
        if (petF) petF.update(dt);
      });
    });
  }

  /* ---------- נסיעה במעלית (מעבר בין קומות) ---------- */
  function fadeEl() {
    let el = $('#lift-fade');
    if (el) return el;
    el = document.createElement('div');
    el.id = 'lift-fade'; el.setAttribute('role', 'status'); el.setAttribute('aria-live', 'polite');
    el.innerHTML = '<div class="lift-card"><span class="lift-arrow" aria-hidden="true"></span><b></b><small></small></div>';
    document.body.appendChild(el);
    return el;
  }
  const wait = (ms) => new Promise((r) => setTimeout(r, ms));
  let riding = false;
  async function ride(to) {
    const el = fadeEl();
    el.querySelector('.lift-arrow').textContent = to ? '↑' : '↓';
    el.querySelector('b').textContent = to ? 'קומה 1' : 'קומת קרקע · רחבת הבסטות';
    el.querySelector('small').textContent = to ? 'אולם הבסטות · 12 דוכנים' : 'רחוב הבסטות ומשאית S.Y';
    const still = document.body.classList.contains('a11y-still');
    // בקניון המקורה: קודם עולים במדרגות הנעות (רואים את הקומה מתקרבת), ואז מעבר רך לאולם
    if (GAL && to === 1 && window.StoreGalleria && !still) await window.StoreGalleria.escalate();
    el.classList.add('on');
    await wait(still ? 150 : 520);
    jump(ARRIVE[to]);
    await wait(still ? 250 : 750);
    el.classList.remove('on');
    await wait(still ? 100 : 380);
  }
  function jump(v) {
    const rig = $('#rig').object3D;
    const cam = $('#camera');
    rig.position.x = v.x; rig.position.z = v.z;
    cam.object3D.position.x = 0; cam.object3D.position.z = 0;
    const lc = cam.components['look-controls'];
    if (lc) { lc.yawObject.rotation.y = v.yaw; lc.pitchObject.rotation.x = v.pitch; }
    const w = $('#rig').components.walker; if (w) { w.last = null; w.rideY = null; w.flying = false; }
  }
  function camFloor() { const p = new THREE.Vector3(); $('#camera').object3D.getWorldPosition(p); return floorOf(p.z); }

  function patchNav() {
    const V = window.VRStore;
    if (!V || !V.Nav || V.Nav._floors) return;
    const Nav = V.Nav;
    const orig = Nav.go.bind(Nav);
    Nav._floors = true;
    Nav.go = function (id, opts = {}) {
      const v = typeof id === 'string' ? this.view(id) : id;
      if (!v) return Promise.resolve();
      const from = camFloor(), to = floorOf(v.z);
      if (from === to || V.inVR()) return orig(id, opts);
      if (riding) return Promise.resolve();
      riding = true;
      // קודם הולכים אל המעלית, אחר כך "נוסעים", ובקומה השנייה ממשיכים ליעד
      const toLift = from === 0 ? (GAL ? { x: LIFT_UP.x, z: LIFT_UP.z, yaw: 0, pitch: 0.05 } : { x: LIFT_UP.x - 1.3, z: LIFT_UP.z, yaw: -Math.PI / 2, pitch: 0 }) : { x: HALL.x - HALL.lx + 1.4, z: HALL.z, yaw: Math.PI / 2, pitch: 0 };
      return orig(toLift, { speed: 3.2 })
        .then(() => ride(to))
        .then(() => { riding = false; return orig(id, opts); })
        .catch(() => { riding = false; });
    };
  }

  /* הליכה: האולם הוא אזור הליכה נוסף, והבסטות חוסמות */
  function patchWalk() {
    const Tk = window.StoreTruck;
    if (!Tk || Tk._floors) return;
    const orig = Tk.walkable.bind(Tk);
    Tk._floors = true;
    Tk.walkable = (x, z) => {
      if (z < -40) {
        if (!inHall(x, z)) return false;
        const obst = (window.StorePlaza && window.StorePlaza.obstacles) || [];
        return !obst.some(([ox, oz, r]) => oz < -40 && Math.hypot(x - ox, z - oz) < r - 0.15);
      }
      if (!GAL && Math.hypot(x - (LIFT_UP.x + 0.4), z - LIFT_UP.z) < 1.0) return false;
      return orig(x, z);
    };
    const rig = $('#rig');
    if (rig) rig.setAttribute('thumbstick-move', 'minZ', -66);
  }

  /* מצלמת גוף שלישי: לא יוצאת מקירות האולם */
  function camOk(eye, test) {
    if (floorOf(eye.z) === 0) return floorOf(test.z) === 0;
    return Math.abs(test.x - HALL.x) < HALL.lx - 0.25 && Math.abs(test.z - HALL.z) < HALL.lz - 0.25 && test.y < HALL.h - 0.2;
  }

  AFRAME.registerComponent('floor1', {
    init() {
      const scene = this.el.sceneEl;
      const root = new THREE.Group();
      this.el.setObject3D('mesh', root);
      const start = () => {
        loadHall(root);
        if (!GAL) liftBooth(root);
        shoppers(root);
        patchNav(); patchWalk();
        // מעליות: לחיצה על הדלתות
        if (!GAL) hotspot(scene, { x: LIFT_UP.x - 1.0, y: 1.3, z: LIFT_UP.z }, -90, 1.6, 2.6, 'מעלית לקומה 1', () => window.VRStore.Nav.go('floor1'));
        hotspot(scene, { x: HALL.x - HALL.lx + 0.25, y: 1.3, z: HALL.z }, 90, 4.4, 2.6, 'מעלית לרחבה', () => window.VRStore.Nav.go('outside'));
      };
      if (document.body.classList.contains('store-ready')) start();
      else { const iv = setInterval(() => { if (document.body.classList.contains('store-ready')) { clearInterval(iv); start(); } }, 300); }
    },
    tick(t, dt) { const s = Math.min(dt, 50) / 1000; anims.forEach((fn) => fn(s)); },
  });

  window.StoreFloor1 = { HALL, LIFT_UP, floorOf, inHall, camOk, ride };
})();
