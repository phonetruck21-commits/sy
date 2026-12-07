/* מנוע התמחור של S.Y Phone Truck
 *
 * מחיר מכירה = מחיר ספק + תוספת גורפת (ברירת מחדל 350 ₪).
 * החוק חל על כל מוצר ועל כל גרסה שלו (צבע, דגם, נפח אחסון): לכל גרסה אפשר מחיר ספק משלה,
 * ואם אין – חל עליה מחיר הספק של המוצר.
 *
 * פרטיות: מחירי הספק והתוספת נשמרים רק בשרת, בקובץ data/pricing.json (התיקייה data/ לא נכנסת ל-git
 * ולא מוגשת לדפדפן). ללקוחות, לחנות הווירטואלית ולמוכר ה-AI מגיע רק מחיר המכירה הסופי.
 *
 * פרסום: שינוי נכנס לתוקף רק אחרי בדיקת תקינות שעוברת על כל המחירים. אם יש שגיאה – שום מחיר לא משתנה.
 */
'use strict';

const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

const FILE = process.env.PRICING_FILE || path.join(__dirname, 'data', 'pricing.json');
const DEFAULT_MARKUP = 350;
const LIMITS = { minCost: 1, maxCost: 100000, minMarkup: 0, maxMarkup: 10000, maxPrice: 100000 };

let PRODUCTS = [];
let state = { markup: DEFAULT_MARKUP, costs: {}, published: null, history: [] };
const original = new Map(); // המחירים הידניים מהקטלוג – בשימוש רק עד הפרסום הראשון

const round2 = (n) => Math.round(n * 100) / 100;

function load() {
  try { state = { ...state, ...JSON.parse(fs.readFileSync(FILE, 'utf8')) }; } catch (e) { /* עוד לא הוגדר */ }
}
function save() {
  fs.mkdirSync(path.dirname(FILE), { recursive: true });
  const tmp = FILE + '.tmp';
  fs.writeFileSync(tmp, JSON.stringify(state, null, 2), { mode: 0o600 });
  fs.renameSync(tmp, FILE);
}

/* מחיר הספק של מוצר/גרסה (null אם חסר) */
function costOf(costs, productId, variantId) {
  const c = costs[productId];
  if (!c) return null;
  if (variantId && c.variants && c.variants[variantId] != null) return Number(c.variants[variantId]);
  return c.base != null ? Number(c.base) : null;
}

/* חישוב כל המחירים + בדיקת תקינות. לא משנה כלום – רק מחזיר דוח */
function compute(markup, costs) {
  const errors = [], rows = [];
  const m = Number(markup);
  if (!Number.isFinite(m) || m < LIMITS.minMarkup || m > LIMITS.maxMarkup) errors.push(`תוספת לא תקינה: ${markup}`);
  const prices = {};
  for (const p of PRODUCTS) {
    const units = p.variants && p.variants.length ? p.variants.map((v) => ({ vid: v.id, label: v.label })) : [{ vid: null, label: '' }];
    const out = { variants: {} };
    for (const u of units) {
      const name = u.vid ? `${p.name} – ${u.label}` : p.name;
      const cost = costOf(costs, p.id, u.vid);
      if (cost == null) { errors.push(`חסר מחיר ספק: ${name}`); continue; }
      if (!Number.isFinite(cost) || cost < LIMITS.minCost || cost > LIMITS.maxCost) { errors.push(`מחיר ספק לא תקין (${cost}): ${name}`); continue; }
      const price = round2(cost + m);
      if (!(price > cost)) errors.push(`מחיר המכירה לא גבוה ממחיר הספק: ${name}`);
      if (price > LIMITS.maxPrice) errors.push(`מחיר גבוה מדי (${price}): ${name}`);
      if (Math.abs(price - cost - m) > 0.005) errors.push(`שגיאת חישוב: ${name}`);
      rows.push({ id: p.id, variant: u.vid, name, cost, price });
      if (u.vid) out.variants[u.vid] = price; else out.price = price;
    }
    const vp = Object.values(out.variants);
    if (vp.length) out.price = Math.min(...vp); // "החל מ-" בתצוגה; בסל ובקופה – מחיר הגרסה שנבחרה
    if (vp.length && vp.every((x) => x === out.price)) out.variants = {};
    prices[p.id] = out;
  }
  // מחירי ספק של מוצרים או גרסאות שלא קיימים בקטלוג – כנראה טעות הקלדה
  for (const [id, c] of Object.entries(costs || {})) {
    const p = PRODUCTS.find((x) => x.id === id);
    if (!p) { errors.push(`מחיר ספק למוצר שלא קיים בקטלוג: ${id}`); continue; }
    for (const vid of Object.keys((c && c.variants) || {})) if (!(p.variants || []).some((v) => v.id === vid)) errors.push(`מחיר ספק לגרסה שלא קיימת: ${id}|${vid}`);
  }
  return { ok: errors.length === 0, errors, rows, prices, markup: m, count: rows.length };
}

/* החלת המחירים שפורסמו על הקטלוג בזיכרון (השרת, הקופה ומוכר ה-AI קוראים משם) */
function applyPublished() {
  const pub = state.published;
  for (const p of PRODUCTS) {
    const o = original.get(p.id);
    if (!pub) { p.price = o.price; p.oldPrice = o.oldPrice; (p.variants || []).forEach((v) => { delete v.price; }); continue; }
    const r = pub.prices[p.id];
    if (!r) { p.price = o.price; p.oldPrice = o.oldPrice; continue; } // מוצר חדש בלי מחיר ספק (המכירה שלו חסומה)
    p.price = r.price;
    // מחיר "לפני מבצע" מהקטלוג הידני כבר לא משקף מחיר אמיתי קודם – לא מציגים אותו
    p.oldPrice = undefined;
    (p.variants || []).forEach((v) => { if (r.variants[v.id] != null) v.price = r.variants[v.id]; else delete v.price; });
  }
}

function publish(markup, costs, who) {
  const rep = compute(markup, costs);
  if (!rep.ok) return rep;
  state.markup = rep.markup;
  state.costs = costs;
  state.published = { at: new Date().toISOString(), markup: rep.markup, prices: rep.prices };
  state.history = [{ at: state.published.at, markup: rep.markup, by: who || 'admin', items: rep.count }, ...(state.history || [])].slice(0, 50);
  save();
  applyPublished();
  return rep;
}

/* מחיר של שורה בסל: מחיר הגרסה, ואם אין – מחיר המוצר */
function priceOf(product, variant) {
  return variant && variant.price != null ? variant.price : product.price;
}

/* מה שהדפדפן מקבל – רק מחירי מכירה סופיים */
function publicPrices() {
  const out = {};
  for (const p of PRODUCTS) {
    out[p.id] = { price: p.price, ...(p.oldPrice ? { oldPrice: p.oldPrice } : {}) };
    const vp = {};
    (p.variants || []).forEach((v) => { if (v.price != null) vp[v.id] = v.price; });
    if (Object.keys(vp).length) out[p.id].variants = vp;
  }
  return out;
}

/* ייבוא רשימת מחירי ספק מטקסט (CSV): מזהה-מוצר,גרסה(לא חובה),מחיר */
function parseCsv(text) {
  const costs = {}, errors = [];
  String(text || '').split(/\r?\n/).forEach((line, i) => {
    const t = line.trim();
    if (!t || t.startsWith('#')) return;
    const parts = t.split(/[,;\t]/).map((s) => s.trim());
    if (parts.length < 2) { errors.push(`שורה ${i + 1}: צריך מזהה ומחיר`); return; }
    const [id, a, b] = parts;
    const vid = parts.length >= 3 ? a : '';
    const cost = Number(String(parts.length >= 3 ? b : a).replace(/[₪\s]/g, ''));
    if (!/^[\w-]{1,60}$/.test(id) || (vid && !/^[\w-]{1,60}$/.test(vid)) || !Number.isFinite(cost)) { errors.push(`שורה ${i + 1}: לא תקינה`); return; }
    costs[id] = costs[id] || {};
    if (vid) (costs[id].variants = costs[id].variants || {})[vid] = cost; else costs[id].base = cost;
  });
  return { costs, errors };
}

function cleanCosts(input) {
  const out = {};
  for (const [id, c] of Object.entries(input || {})) {
    if (!/^[\w-]{1,60}$/.test(id) || !c || typeof c !== 'object') continue;
    const e = {};
    if (c.base !== '' && c.base != null) e.base = Number(c.base);
    for (const [vid, v] of Object.entries(c.variants || {})) if (/^[\w-]{1,60}$/.test(vid) && v !== '' && v != null) (e.variants = e.variants || {})[vid] = Number(v);
    if (e.base != null || e.variants) out[id] = e;
  }
  return out;
}

/* ---------- ניהול (רק עם ADMIN_TOKEN) ---------- */
function authed(req) {
  const want = process.env.ADMIN_TOKEN || '';
  const got = String(req.get('authorization') || '').replace(/^Bearer\s+/i, '');
  if (want.length < 12 || !got) return false;
  const a = Buffer.from(want), b = Buffer.from(got);
  return a.length === b.length && crypto.timingSafeEqual(a, b);
}

function router(express) {
  const r = express.Router();
  // מחירי מכירה לדפדפן: נטען מיד אחרי js/products.js ומעדכן את הקטלוג לפני שהחנות נבנית
  r.get('/js/prices.js', (req, res) => {
    res.set('Cache-Control', 'no-store');
    res.type('application/javascript').send(`/* מחירי מכירה סופיים מהשרת */
(function (P) { if (!window.PRODUCTS) return; window.PRODUCTS.forEach(function (p) { var r = P[p.id]; if (!r) return; p.price = r.price; if (r.oldPrice) p.oldPrice = r.oldPrice; else delete p.oldPrice; (p.variants || []).forEach(function (v) { if (r.variants && r.variants[v.id] != null) v.price = r.variants[v.id]; else delete v.price; }); }); })(${JSON.stringify(publicPrices())});\n`);
  });
  r.get('/api/prices', (req, res) => { res.set('Cache-Control', 'no-store'); res.json(publicPrices()); });

  const admin = express.Router();
  admin.use(express.json({ limit: '200kb' }));
  admin.use((req, res, next) => {
    if ((process.env.ADMIN_TOKEN || '').length < 12) return res.status(503).json({ error: 'ניהול המחירים כבוי: צריך להגדיר ADMIN_TOKEN (לפחות 12 תווים) בהגדרות השרת' });
    if (!authed(req)) return res.status(401).json({ error: 'קוד מנהל שגוי' });
    next();
  });
  admin.get('/', (req, res) => {
    const rep = compute(state.markup, state.costs);
    res.json({
      markup: state.markup, defaultMarkup: DEFAULT_MARKUP, costs: state.costs, published: state.published ? { at: state.published.at, markup: state.published.markup } : null,
      history: state.history || [], report: { ok: rep.ok, errors: rep.errors, count: rep.count },
      products: PRODUCTS.map((p) => ({ id: p.id, name: p.name, price: p.price, variants: (p.variants || []).map((v) => ({ id: v.id, label: v.label, price: v.price != null ? v.price : p.price })) })),
    });
  });
  // בדיקה בלבד (בלי לשנות)
  admin.post('/check', (req, res) => {
    const costs = req.body.csv != null ? parseCsv(req.body.csv) : { costs: cleanCosts(req.body.costs), errors: [] };
    const rep = compute(req.body.markup != null ? req.body.markup : state.markup, costs.costs);
    res.json({ ...rep, errors: [...costs.errors, ...rep.errors], ok: rep.ok && !costs.errors.length, costs: costs.costs });
  });
  // פרסום: בדיקת תקינות, ורק אם הכל תקין – המחירים מתעדכנים בכל המקומות
  admin.post('/publish', (req, res) => {
    const costs = req.body.costs ? cleanCosts(req.body.costs) : state.costs;
    const markup = req.body.markup != null ? Number(req.body.markup) : state.markup;
    const rep = publish(markup, costs, 'admin');
    res.status(rep.ok ? 200 : 422).json({ ok: rep.ok, errors: rep.errors, count: rep.count, markup: rep.markup });
  });
  r.use('/api/admin/pricing', admin);
  return r;
}

function init(products) {
  PRODUCTS = products;
  for (const p of PRODUCTS) original.set(p.id, { price: p.price, oldPrice: p.oldPrice });
  load();
  if (state.published) {
    // הקטלוג השתנה מאז הפרסום? מחשבים מחדש; אם החישוב נכשל – לא מוכרים במחיר לא בדוק
    const rep = compute(state.markup, state.costs);
    if (rep.ok) state.published.prices = rep.prices;
    else console.warn('[pricing] בדיקת תקינות נכשלה בעלייה:', rep.errors.join(' | '));
    pricingBlocked = !rep.ok;
    applyPublished();
  }
  return module.exports;
}
let pricingBlocked = false;
const blocked = () => pricingBlocked;

module.exports = { init, router, compute, publish, priceOf, publicPrices, parseCsv, blocked, DEFAULT_MARKUP, _state: () => state, _reset: () => { state = { markup: DEFAULT_MARKUP, costs: {}, published: null, history: [] }; } };
