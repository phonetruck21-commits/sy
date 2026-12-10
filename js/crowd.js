/* קהל הקונים בקניון המקורה (רק עם ?world=galleria).
 * כל קונה: דמות Rocketbox אחרת, קצב הליכה משלו ומסלול בין כמה בסטות.
 * ניווט על גרף פשוט: נקודות עמידה מול כל בסטה + שני נתיבי הליכה במעבר (ימין לכל כיוון).
 * מול בסטה: מאט, מסתובב אל הסחורה, נשאר כמה שניות וממשיך.
 * הימנעות מקומית: שומרים מרחק זה מזה, ומפנים דרך למבקר (מאטים וזזים הצידה).
 * לא נכנסים לבסטות ולא למשאית – התנועה מוגבלת לשטח המעבר.
 * כמות לפי המכשיר: 12 במחשב, 7 בנייד, 6 במשקף.
 */
(function () {
  'use strict';
  const W = window.StoreWorld;
  if (!W || !W.galleria) { AFRAME.registerComponent('crowd', {}); return; }
  const $ = (s) => document.querySelector(s);
  const AV = ['Female_Adult_01', 'Male_Adult_08', 'Business_Female_01', 'Male_Adult_16', 'Female_Adult_08', 'Male_Adult_09', 'Female_Adult_17', 'Custom_Male_01', 'Female_Child_01', 'Male_Adult_08', 'Female_Adult_01', 'Male_Child_01'];
  const STALLS = ['F1', 'F2', 'F3', 'L1', 'L2', 'L3', 'L4', 'R1', 'R2', 'R3', 'R4'];
  const LANE = 1.5, XMAX = 5.6, ZMIN = 3.7, ZMAX = 32.6;
  const rnd = (a, b) => a + Math.random() * (b - a);
  const wrap = (a) => Math.atan2(Math.sin(a), Math.cos(a));

  function stops() {
    const SM = window.StoreMall;
    const out = STALLS.map((id) => {
      const p = SM.slotPose(id);
      const dx = Math.sin(p.ry), dz = Math.cos(p.ry);
      return { id, x: p.x + dx * 1.55, z: p.z + dz * 1.55, px: Math.cos(p.ry), pz: -Math.sin(p.ry), w: 0.9, face: p.ry + Math.PI, t: [3, 7] };
    });
    // מול חנות הדגל – בצדי המדרגות, כדי לא לחסום את המבט אל המשאית
    [-1, 1].forEach((sd) => out.push({ id: `truck${sd}`, x: sd * 3.3, z: 3.95, px: 1, pz: 0, w: 0.4, face: Math.PI + sd * 0.3, t: [4, 9] }));
    [-1, 1].forEach((sd) => out.push({ id: `door${sd}`, x: sd * 3.9, z: 32.2, px: 0, pz: 1, w: 0.3, face: 0, t: [1, 3] })); // ליד הדלתות
    out.push({ id: 'dir', x: 2.6, z: 28.3, px: 0, pz: 1, w: 0.3, face: Math.PI / 2 + 0.6, t: [2, 4] }); // עמדת המדריך
    return out;
  }

  class Agent {
    constructor(person, i, S) {
      this.p = person; this.S = S; this.i = i;
      this.speed = rnd(0.85, 1.35) * (/Child/.test(AV[i % AV.length]) ? 1.12 : 1);
      this.wps = []; this.state = 'browse'; this.t = rnd(0.5, 6);
      const s = S[Math.floor(Math.random() * S.length)];
      this.stop = s;
      const o = person.object;
      const j = rnd(-1, 1) * s.w;
      o.position.set(s.x + s.px * j, 0, s.z + s.pz * j);
      o.rotation.y = s.face;
      this.v = 0;
    }
    get pos() { return this.p.object.position; }
    next() {
      let s; do { s = this.S[Math.floor(Math.random() * this.S.length)]; } while (s === this.stop);
      this.stop = s;
      const o = this.pos, j = rnd(-1, 1) * s.w;
      const goal = { x: s.x + s.px * j, z: s.z + s.pz * j, last: true };
      const dz = goal.z - o.z, sameSide = Math.sign(goal.x) === Math.sign(o.x) && Math.abs(goal.x) > 3 && Math.abs(o.x) > 3;
      this.wps = [];
      if (sameSide && Math.abs(dz) < 8) {
        // לאורך אותה שורה: צעד אחד פנימה כדי לא להתחכך בדלפקים
        const lx = Math.sign(o.x) * 4.4;
        this.wps.push({ x: lx, z: o.z + Math.sign(dz) * 0.5 }, { x: lx, z: goal.z - Math.sign(dz) * 0.6 });
      } else if (Math.abs(dz) > 1.5) {
        // הנתיב הימני בכיוון ההליכה
        const lx = (dz < 0 ? LANE : -LANE) + rnd(-0.35, 0.35);
        this.wps.push({ x: lx, z: o.z + Math.sign(dz) * 1.0 }, { x: lx, z: goal.z - Math.sign(dz) * 1.4 });
      }
      this.wps.push(goal);
      this.state = 'walk';
    }
    update(dt, all, me) {
      const o = this.p.object, pos = o.position;
      if (this.state === 'browse') {
        this.t -= dt;
        o.rotation.y += wrap(this.stop.face - o.rotation.y) * Math.min(1, dt * 2.5);
        this.v += (0 - this.v) * Math.min(1, dt * 6);
        this.p.update(dt, this.v);
        if (this.t <= 0) this.next();
        return;
      }
      const wp = this.wps[0];
      let dx = wp.x - pos.x, dz = wp.z - pos.z;
      const d = Math.hypot(dx, dz);
      if (d < (wp.last ? 0.12 : 0.45)) {
        this.wps.shift();
        if (!this.wps.length) { this.state = 'browse'; this.t = rnd(...this.stop.t); }
        this.p.update(dt, this.v);
        return;
      }
      dx /= d; dz /= d;
      let sp = this.speed * (wp.last ? 0.3 + 0.7 * Math.min(1, d / 1.6) : 1); // מאט לקראת הבסטה
      let sx = 0, sz = 0;
      // שמירת מרחק מקונים אחרים
      for (const a of all) {
        if (a === this || !a.p.object.visible) continue;
        const ex = pos.x - a.pos.x, ez = pos.z - a.pos.z, dd = Math.hypot(ex, ez);
        if (dd > 1e-3 && dd < 0.95) { const f = (0.95 - dd) / 0.95; sx += (ex / dd) * f * 1.3; sz += (ez / dd) * f * 1.3; if (dx * -ex + dz * -ez > 0.5 * dd) sp *= 0.75; }
      }
      // מפנים דרך למבקר: מאטים וזזים הצידה כשהוא לפנינו
      const ex = pos.x - me.x, ez = pos.z - me.z, dd = Math.hypot(ex, ez);
      if (dd < 2.2 && dd > 1e-3) {
        const ahead = (dx * -ex + dz * -ez) / dd;
        if (ahead > 0.2) {
          sp *= THREE.MathUtils.clamp((dd - 0.75) / 1.4, 0.12, 1);
          let px = -dz, pz = dx; if (px * ex + pz * ez < 0) { px = -px; pz = -pz; }
          sx += px * (2.2 - dd) * 0.8; sz += pz * (2.2 - dd) * 0.8;
        }
        if (dd < 0.85) { sx += (ex / dd) * (0.85 - dd) * 3; sz += (ez / dd) * (0.85 - dd) * 3; }
      }
      const vx = dx * sp + sx, vz = dz * sp + sz;
      pos.x = THREE.MathUtils.clamp(pos.x + vx * dt, -XMAX, XMAX);
      pos.z = THREE.MathUtils.clamp(pos.z + vz * dt, ZMIN, ZMAX);
      const v = Math.hypot(vx, vz);
      this.v += (v - this.v) * Math.min(1, dt * 5);
      if (v > 0.05) o.rotation.y += wrap(Math.atan2(vx, vz) - o.rotation.y) * Math.min(1, dt * 6);
      this.p.update(dt, this.v);
    }
  }

  AFRAME.registerComponent('crowd', {
    init() {
      this.agents = [];
      this.riders = [];
      this.me = new THREE.Vector3();
      const vr = /OculusBrowser|Quest/i.test(navigator.userAgent);
      this.count = vr ? 6 : W.low ? 7 : 12;
      this.vrCount = 6;
      const start = () => {
        const C = window.StoreCharacters;
        if (!C || !C.person || !window.StoreMall) return;
        const S = stops();
        const g = new THREE.Group();
        for (let i = 0; i < this.count; i++) {
          const person = C.person({ avatar: AV[i % AV.length], idle: i % 3 ? 'look' : 'talk' });
          g.add(person.object);
          this.agents.push(new Agent(person, i, S));
        }
        // רוכבים על המדרגות הנעות: עולים/יורדים, נעלמים בקצה וחוזרים אחרי כמה שניות
        const GA = window.StoreGalleria;
        if (GA && GA.ESC) {
          const n = W.low ? 1 : 2;
          for (let i = 0; i < n; i++) {
            const up = i === 0, person = C.person({ avatar: ['Female_Adult_17', 'Male_Adult_16'][i], idle: 'look' });
            g.add(person.object);
            this.riders.push({ person, up, x: up ? GA.ESC.up : GA.ESC.down, t: i * 4, z: 0, wait: i * 3 });
          }
        }
        this.el.object3D.add(g);
      };
      const wait = setInterval(() => { if (document.body.classList.contains('store-ready') && window.StoreMall) { clearInterval(wait); start(); } }, 300);
      const scene = this.el.sceneEl;
      scene.addEventListener('enter-vr', () => this.agents.forEach((a, i) => { a.p.object.visible = i < this.vrCount; }));
      scene.addEventListener('exit-vr', () => this.agents.forEach((a) => { a.p.object.visible = true; }));
    },
    tick(t, dt) {
      if (!this.agents.length && !this.riders.length) return;
      const s = Math.min(dt, 50) / 1000;
      $('#camera').object3D.getWorldPosition(this.me);
      for (const a of this.agents) if (a.p.object.visible) a.update(s, this.agents, this.me);
      const GA = window.StoreGalleria;
      for (const r of this.riders) {
        const o = r.person.object, E = GA.ESC;
        if (r.wait > 0) { r.wait -= s; o.visible = false; if (r.wait <= 0) r.z = r.up ? E.zb + 0.7 : E.zt - 0.7; continue; }
        o.visible = !this.el.sceneEl.is('vr-mode') || this.riders.indexOf(r) === 0;
        r.z += (r.up ? -1 : 1) * 0.55 * s;
        o.position.set(r.x, GA.escY(r.z), r.z);
        o.rotation.y = r.up ? Math.PI : 0;
        r.person.update(s, 0);
        if ((r.up && r.z < E.zt - 0.8) || (!r.up && r.z > E.zb + 0.8)) r.wait = 3 + Math.random() * 4;
      }
    },
  });
})();
