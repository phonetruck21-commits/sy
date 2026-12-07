/* בדיקות למנוע התמחור: מחיר מכירה = מחיר ספק + תוספת, לכל מוצר ולכל גרסה, בלי לחשוף עלויות */
'use strict';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
const path = require('path');

const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'sy-pricing-'));
process.env.PRICING_FILE = path.join(dir, 'pricing.json');
process.env.ADMIN_TOKEN = 'test-admin-token-123';
const { app, buildOrder } = require('../server.js');
const pricing = require('../pricing.js');
const { PRODUCTS } = require('../js/products.js');

// מחירי ספק לבדיקה: מחיר ייחודי לכל מוצר, וגרסה אחת עם מחיר ספק שונה
const costs = {};
PRODUCTS.forEach((p, i) => { costs[p.id] = { base: 1000 + i * 37.5 }; });
const pv = PRODUCTS.find((p) => p.variants && p.variants.length > 1);
costs[pv.id].variants = { [pv.variants[1].id]: costs[pv.id].base + 80 };
const costOf = (p, v) => (v && costs[p.id].variants && costs[p.id].variants[v.id] != null ? costs[p.id].variants[v.id] : costs[p.id].base);

let server, base;
test.before(async () => { server = app.listen(0); await new Promise((r) => server.once('listening', r)); base = `http://127.0.0.1:${server.address().port}`; });
test.after(() => server.close());
const admin = (url, body) => fetch(base + url, { method: body ? 'POST' : 'GET', headers: { Authorization: 'Bearer test-admin-token-123', 'Content-Type': 'application/json' }, body: body && JSON.stringify(body) });

test('ניהול חסום בלי קוד מנהל', async () => {
  assert.strictEqual((await fetch(base + '/api/admin/pricing')).status, 401);
  assert.strictEqual((await fetch(base + '/api/admin/pricing', { headers: { Authorization: 'Bearer wrong-token-xxxxx' } })).status, 401);
});

test('בדיקת תקינות חוסמת פרסום כשחסר מחיר ספק – ושום מחיר לא משתנה', async () => {
  const before = JSON.stringify(pricing.publicPrices());
  const partial = { ...costs }; delete partial[PRODUCTS[0].id];
  const r = await admin('/api/admin/pricing/publish', { markup: 350, costs: partial });
  assert.strictEqual(r.status, 422);
  const j = await r.json();
  assert.ok(j.errors.some((e) => e.includes('חסר מחיר ספק')));
  assert.strictEqual(JSON.stringify(pricing.publicPrices()), before);
});

test('ערכים לא תקינים נתפסים', () => {
  assert.ok(!pricing.compute(-5, costs).ok);
  assert.ok(!pricing.compute(350, { ...costs, [PRODUCTS[0].id]: { base: 0 } }).ok);
  assert.ok(!pricing.compute(350, { ...costs, 'no-such-product': { base: 10 } }).ok);
  assert.ok(!pricing.compute(350, { ...costs, [PRODUCTS[0].id]: { base: 10, variants: { nope: 5 } } }).ok);
});

test('פרסום עם תוספת 350: כל מוצר וכל גרסה = מחיר ספק + 350', async () => {
  const r = await admin('/api/admin/pricing/publish', { markup: 350, costs });
  assert.strictEqual(r.status, 200, JSON.stringify(await r.clone().json()));
  let n = 0;
  for (const p of PRODUCTS) {
    for (const v of p.variants && p.variants.length ? p.variants : [null]) {
      const want = costOf(p, v) + 350;
      assert.strictEqual(pricing.priceOf(p, v), want, `${p.id}|${v && v.id}`);
      const key = v ? `${p.id}|${v.id}` : p.id;
      const o = buildOrder({ [key]: 2 });
      assert.strictEqual(Number(o.body.purchase_units[0].items[0].unit_amount.value), want);
      n++;
    }
    if (p.oldPrice) assert.ok(p.oldPrice > p.price, `oldPrice ${p.id}`);
  }
  assert.ok(n > PRODUCTS.length);
});

test('הדפדפן ומוכר ה-AI מקבלים את אותם מחירים, בלי עלויות', async () => {
  const api = await (await fetch(base + '/api/prices')).json();
  const js = await (await fetch(base + '/js/prices.js')).text();
  for (const p of PRODUCTS) {
    assert.strictEqual(api[p.id].price, p.price);
    (p.variants || []).forEach((v) => { if (v.price != null) assert.strictEqual(api[p.id].variants[v.id], v.price); });
  }
  const all = JSON.stringify(api) + js;
  assert.ok(!/cost|markup|supplier|ספק/i.test(all), 'אסור לחשוף עלויות');
  for (const c of Object.values(costs)) assert.ok(!all.includes(String(c.base)), `מחיר ספק דלף: ${c.base}`);
  // הקוד ב-prices.js מעדכן את הקטלוג בדפדפן לאותם מחירים
  const win = { PRODUCTS: JSON.parse(JSON.stringify(require('../js/products.js').PRODUCTS)) };
  new Function('window', js)(win);
  win.PRODUCTS.forEach((p) => assert.strictEqual(p.price, api[p.id].price));
  // מוכר ה-AI: המחירים בהנחיה הם המחירים שפורסמו
  const prompt = require('../seller.js').systemPrompt(false);
  for (const p of PRODUCTS) assert.ok(prompt.includes(`מחיר: ${p.price} `), `מחיר במוכר: ${p.id}`);
  const vp = pv.variants[1];
  assert.ok(prompt.includes(`${vp.label} (${vp.price} `), 'מחיר גרסה במוכר');
  for (const c of Object.values(costs)) assert.ok(!prompt.includes(String(c.base)), `מחיר ספק דלף למוכר: ${c.base}`);
});

test('שינוי התוספת בלחיצה אחת מעדכן את כל המחירים', async () => {
  const r = await admin('/api/admin/pricing/publish', { markup: 400 });
  assert.strictEqual(r.status, 200);
  for (const p of PRODUCTS) for (const v of p.variants && p.variants.length ? p.variants : [null]) assert.strictEqual(pricing.priceOf(p, v), costOf(p, v) + 400);
  const st = await (await admin('/api/admin/pricing')).json();
  assert.strictEqual(st.markup, 400);
  assert.ok(st.report.ok);
  await admin('/api/admin/pricing/publish', { markup: 350 });
});

test('ייבוא CSV', () => {
  const { costs: c, errors } = pricing.parseCsv('nova-x-pro,3940\nnova-x-pro,desert,3990\n# הערה\ncharger-45;59 ₪\nbad line');
  assert.deepStrictEqual(c['nova-x-pro'], { base: 3940, variants: { desert: 3990 } });
  assert.strictEqual(c['charger-45'].base, 59);
  assert.strictEqual(errors.length, 1);
});
