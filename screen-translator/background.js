// Service worker: performs the translation requests (avoids page CORS limits) and caches results.
const API = 'https://translate.googleapis.com/translate_a/single?client=gtx&sl=en&tl=iw&dt=t&q=';
const memCache = new Map();
const BATCH_CHARS = 1800;

async function translateOne(text) {
  const res = await fetch(API + encodeURIComponent(text));
  if (!res.ok) throw new Error('HTTP ' + res.status);
  const data = await res.json();
  return (data[0] || []).map(part => part[0]).join('');
}

// Translate many strings in few requests by joining them with new lines.
async function translateBatch(texts) {
  const joined = await translateOne(texts.join('\n'));
  const lines = joined.split('\n');
  if (lines.length === texts.length) return lines.map(l => l.trim());
  // Line count mismatch – fall back to one request per string.
  return Promise.all(texts.map(t => translateOne(t).catch(() => t)));
}

async function translateAll(texts) {
  const stored = await chrome.storage.local.get(texts.filter(t => !memCache.has(t)).map(k => 'tr:' + k));
  for (const [k, v] of Object.entries(stored)) memCache.set(k.slice(3), v);

  const missing = [...new Set(texts.filter(t => !memCache.has(t)))];
  const batches = [];
  let cur = [], len = 0;
  for (const t of missing) {
    if (cur.length && len + t.length > BATCH_CHARS) { batches.push(cur); cur = []; len = 0; }
    cur.push(t); len += t.length + 1;
  }
  if (cur.length) batches.push(cur);

  const toStore = {};
  for (const batch of batches) {
    try {
      const out = await translateBatch(batch);
      batch.forEach((t, i) => { memCache.set(t, out[i]); toStore['tr:' + t] = out[i]; });
    } catch (e) {
      console.warn('translation failed', e);
    }
  }
  if (Object.keys(toStore).length) chrome.storage.local.set(toStore).catch(() => {});
  return texts.map(t => memCache.get(t) ?? null);
}

chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
  if (msg && msg.type === 'translate') {
    translateAll(msg.texts).then(r => sendResponse({ ok: true, result: r }))
      .catch(e => sendResponse({ ok: false, error: String(e) }));
    return true; // async response
  }
  if (msg && msg.type === 'clearCache') {
    memCache.clear();
    chrome.storage.local.clear().then(() => sendResponse({ ok: true }));
    return true;
  }
});

chrome.runtime.onInstalled.addListener(async () => {
  const s = await chrome.storage.sync.get(['enabled', 'mode']);
  await chrome.storage.sync.set({ enabled: s.enabled ?? true, mode: s.mode ?? 'word' });
});
