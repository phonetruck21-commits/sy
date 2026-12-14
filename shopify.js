/* חיבור ל-Shopify: Shopify היא החנות הראשית של מוצרי S.Y.
 *
 * - המוצרים ב-Shopify מתויגים sy-mall, וה-SKU של כל גרסה הוא "מזהה-מוצר-צבע" (או "מזהה-מוצר" למוצר בלי צבעים),
 *   כך שהסל בקניון מתורגם אחד לאחד לסל ב-Shopify.
 * - בלחיצה על "לתשלום" השרת יוצר סל ב-Shopify (Storefront API) ומחזיר כתובת קופה של Shopify.
 *   התשלום, החשבונית, ההזמנה והמלאי מנוהלים ב-Shopify.
 *
 * הגדרות בשרת בלבד (Render → Environment, או .env):
 *   SHOPIFY_STORE_DOMAIN       הכתובת שמסתיימת ב-.myshopify.com (לא הדומיין הציבורי)
 *   SHOPIFY_STOREFRONT_TOKEN   מפתח Storefront API (Shopify → Settings → Apps → Develop apps / אפליקציית Headless)
 * בלי שתי ההגדרות – הקופה נשארת PayPal כמו קודם.
 */
'use strict';

const API_VERSION = '2025-01';
const TAG = 'sy-mall';

module.exports = function shopify({ PRODUCTS, httpError }) {
  const DOMAIN = String(process.env.SHOPIFY_STORE_DOMAIN || '').trim().replace(/^https?:\/\//, '').replace(/\/.*$/, '');
  const TOKEN = String(process.env.SHOPIFY_STOREFRONT_TOKEN || '').trim();
  const enabled = !!(DOMAIN && TOKEN && /\.myshopify\.com$/.test(DOMAIN));

  async function sf(query, variables) {
    const base = process.env.SHOPIFY_API_BASE || `https://${DOMAIN}`; // SHOPIFY_API_BASE: לבדיקות בלבד
    const res = await fetch(`${base}/api/${API_VERSION}/graphql.json`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-Shopify-Storefront-Access-Token': TOKEN },
      body: JSON.stringify({ query, variables }),
    });
    const json = await res.json().catch(() => ({}));
    if (!res.ok || json.errors) {
      console.error('Shopify storefront error', res.status, JSON.stringify(json.errors || json).slice(0, 500));
      throw httpError(502, 'החיבור ל-Shopify נכשל');
    }
    return json.data;
  }

  // מפת SKU → גרסה ב-Shopify (נשמרת דקה)
  let cache = { at: 0, map: null };
  async function variants() {
    if (cache.map && Date.now() - cache.at < 60000) return cache.map;
    const map = new Map();
    let after = null;
    for (let page = 0; page < 5; page++) {
      const d = await sf(`query($after: String) { products(first: 50, after: $after, query: "tag:${TAG}") {
        pageInfo { hasNextPage endCursor }
        nodes { handle variants(first: 100) { nodes { id sku availableForSale price { amount } compareAtPrice { amount } } } } } }`, { after });
      d.products.nodes.forEach((p) => p.variants.nodes.forEach((v) => {
        if (v.sku) map.set(v.sku, { id: v.id, available: v.availableForSale, price: Number(v.price.amount), compareAt: v.compareAtPrice ? Number(v.compareAtPrice.amount) : null, handle: p.handle });
      }));
      if (!d.products.pageInfo.hasNextPage) break;
      after = d.products.pageInfo.endCursor;
    }
    cache = { at: Date.now(), map };
    return map;
  }

  const skuOf = (id, variantId) => (variantId ? `${id}-${variantId}` : id);

  function router(express) {
    const r = express.Router();

    // מחירים וזמינות מ-Shopify – הקניון מציג אותם במקום המחירים המקומיים
    r.get('/api/shopify/catalog', async (req, res, next) => {
      try {
        if (!enabled) return res.json({ enabled: false, items: {} });
        const map = await variants();
        const items = {};
        map.forEach((v, sku) => { items[sku] = { price: v.price, compareAt: v.compareAt, available: v.available }; });
        res.set('Cache-Control', 'public, max-age=60').json({ enabled: true, items });
      } catch (e) { next(e); }
    });

    // יצירת סל ב-Shopify ומעבר לקופה
    r.post('/api/shopify/checkout', express.json({ limit: '20kb' }), async (req, res, next) => {
      try {
        if (!enabled) throw httpError(503, 'הקופה של Shopify עוד לא מחוברת');
        const items = req.body && req.body.items;
        if (!items || typeof items !== 'object' || Array.isArray(items)) throw httpError(400, 'סל לא תקין');
        const entries = Object.entries(items);
        if (!entries.length) throw httpError(400, 'הסל ריק');
        if (entries.length > 50) throw httpError(400, 'יותר מדי פריטים בסל');
        const map = await variants();
        const lines = entries.map(([key, qty]) => {
          const [id, variantId] = String(key).split('|');
          const product = PRODUCTS.find((p) => p.id === id);
          if (!product) throw httpError(400, 'בסל יש מוצר שאי אפשר לשלם עליו בקופה של Shopify');
          const q = Number(qty);
          if (!Number.isInteger(q) || q < 1 || q > 99) throw httpError(400, `כמות לא תקינה: ${id}`);
          const v = map.get(skuOf(id, variantId));
          if (!v) throw httpError(409, `"${product.name}" עוד לא זמין בחנות ה-Shopify`);
          if (!v.available) throw httpError(409, `"${product.name}" אזל מהמלאי`);
          return { merchandiseId: v.id, quantity: q };
        });

        const d = req.body.delivery || {};
        const t = (s, max) => String(s || '').replace(/[\u0000-\u001f<>]/g, '').trim().slice(0, max);
        const name = t(d.name, 60).split(/\s+/);
        const address = {
          firstName: name[0] || '', lastName: name.slice(1).join(' ') || '',
          address1: [t(d.street, 60), t(d.house, 10)].filter(Boolean).join(' '),
          address2: t(d.apt, 10) ? `דירה ${t(d.apt, 10)}` : '',
          city: t(d.city, 40), zip: t(d.zip, 10).replace(/\D/g, ''), country: 'IL',
          phone: t(d.phone, 20).replace(/[^\d+]/g, ''),
        };
        const input = { lines, attributes: [{ key: 'מקור', value: 'S.Y Mall – קניון וירטואלי' }] };
        if (d.slot) input.attributes.push({ key: 'מועד משלוח', value: t(d.slotLabel || d.slot, 60) });
        if (d.notes) input.note = t(d.notes, 140);
        if (address.city && address.address1) {
          const digits = address.phone.replace(/\D/g, '');
          address.phone = digits.length >= 9 ? (address.phone.startsWith('+') ? '+' + digits : '+972' + digits.replace(/^0/, '')) : '';
          input.buyerIdentity = { countryCode: 'IL', deliveryAddressPreferences: [{ deliveryAddress: address }] };
          if (address.phone) input.buyerIdentity.phone = address.phone;
        }
        const coupon = String(req.body.coupon || '').toUpperCase().replace(/[^A-Z0-9]/g, '').slice(0, 20);
        if (coupon) input.discountCodes = [coupon];

        let out = await sf(`mutation($input: CartInput!) { cartCreate(input: $input) { cart { id checkoutUrl } userErrors { field message } } }`, { input });
        let errs = out.cartCreate.userErrors || [];
        if (errs.length && input.buyerIdentity) { // כתובת/טלפון לא תקינים לפי Shopify – הקונה ימלא אותם בקופה
          delete input.buyerIdentity;
          out = await sf(`mutation($input: CartInput!) { cartCreate(input: $input) { cart { id checkoutUrl } userErrors { field message } } }`, { input });
          errs = out.cartCreate.userErrors || [];
        }
        if (errs.length || !out.cartCreate.cart) {
          console.error('Shopify cartCreate', JSON.stringify(errs));
          throw httpError(502, 'יצירת הסל ב-Shopify נכשלה');
        }
        res.json({ url: out.cartCreate.cart.checkoutUrl });
      } catch (e) { next(e); }
    });
    return r;
  }

  return { enabled, router, variants, skuOf };
};
