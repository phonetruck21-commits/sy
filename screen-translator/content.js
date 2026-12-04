// Content script: finds English text on the page and replaces it with
// Hebrew translation, keeping the original English shown above it.
(() => {
  if (window.__ytTranslatorLoaded) return;
  window.__ytTranslatorLoaded = true;

  const SKIP_TAGS = new Set(['SCRIPT', 'STYLE', 'NOSCRIPT', 'TEXTAREA', 'INPUT', 'SELECT', 'OPTION',
    'CODE', 'PRE', 'KBD', 'SAMP', 'SVG', 'MATH', 'CANVAS', 'IFRAME', 'RT', 'RP', 'TITLE', 'HEAD']);
  const HAS_ENGLISH = /[A-Za-z]{2,}/;
  const WORD_RE = /[A-Za-z]+(?:['’][A-Za-z]+)*/g;
  const MARK = 'data-yt';

  let enabled = false;
  let mode = 'word';
  let observer = null;
  let pending = new Set();
  let timer = null;

  function isSkippable(el) {
    for (let n = el; n && n !== document.body; n = n.parentElement) {
      if (SKIP_TAGS.has(n.tagName)) return true;
      if (n.isContentEditable) return true;
      if (n.hasAttribute && (n.hasAttribute(MARK) || n.getAttribute('translate') === 'no')) return true;
    }
    return false;
  }

  function collect(root) {
    const out = [];
    if (root.nodeType === Node.TEXT_NODE) {
      if (root.parentElement && HAS_ENGLISH.test(root.nodeValue) && !isSkippable(root.parentElement)) out.push(root);
      return out;
    }
    if (root.nodeType !== Node.ELEMENT_NODE || isSkippable(root)) return out;
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, {
      acceptNode(node) {
        if (!HAS_ENGLISH.test(node.nodeValue)) return NodeFilter.FILTER_REJECT;
        const p = node.parentElement;
        if (!p || isSkippable(p)) return NodeFilter.FILTER_REJECT;
        return NodeFilter.FILTER_ACCEPT;
      }
    });
    while (walker.nextNode()) out.push(walker.currentNode);
    return out;
  }

  function translate(texts) {
    return new Promise(resolve => {
      try {
        chrome.runtime.sendMessage({ type: 'translate', texts }, resp => {
          if (chrome.runtime.lastError || !resp || !resp.ok) return resolve(texts.map(() => null));
          resolve(resp.result);
        });
      } catch (e) { resolve(texts.map(() => null)); }
    });
  }

  function makeWrapper(original) {
    const w = document.createElement('span');
    w.setAttribute(MARK, '1');
    w.__ytOriginal = original;
    return w;
  }

  // ---- word mode: every English word becomes <ruby>עברית<rt>English</rt></ruby>
  async function processWordMode(nodes) {
    const words = new Set();
    for (const n of nodes) for (const m of n.nodeValue.matchAll(WORD_RE)) words.add(m[0]);
    const list = [...words];
    const tr = await translate(list);
    const dict = new Map(list.map((w, i) => [w, tr[i]]));

    for (const node of nodes) {
      if (!node.isConnected || !node.parentNode) continue;
      const text = node.nodeValue;
      const lead = text.match(/^\s*/)[0];
      const trail = text.match(/\s*$/)[0];
      const wrap = makeWrapper(text);
      wrap.className = 'yt-line';
      wrap.setAttribute('dir', 'rtl');
      if (lead) wrap.appendChild(document.createTextNode(lead));
      let last = lead.length;
      const body = text.slice(0, text.length - trail.length);
      for (const m of body.matchAll(WORD_RE)) {
        if (m.index < last) continue;
        if (m.index > last) wrap.appendChild(document.createTextNode(body.slice(last, m.index)));
        const he = dict.get(m[0]);
        if (he && he.toLowerCase() !== m[0].toLowerCase()) {
          const ruby = document.createElement('ruby');
          ruby.className = 'yt-word';
          ruby.appendChild(document.createTextNode(he));
          const rt = document.createElement('rt');
          rt.textContent = m[0];
          ruby.appendChild(rt);
          wrap.appendChild(ruby);
        } else {
          wrap.appendChild(document.createTextNode(m[0]));
        }
        last = m.index + m[0].length;
      }
      if (last < body.length) wrap.appendChild(document.createTextNode(body.slice(last)));
      if (trail) wrap.appendChild(document.createTextNode(trail));
      node.parentNode.replaceChild(wrap, node);
    }
  }

  // ---- sentence mode: whole English text above the full Hebrew translation
  async function processSentenceMode(nodes) {
    const keys = nodes.map(n => n.nodeValue.replace(/\s+/g, ' ').trim());
    const unique = [...new Set(keys)];
    const tr = await translate(unique);
    const dict = new Map(unique.map((t, i) => [t, tr[i]]));
    nodes.forEach((node, i) => {
      if (!node.isConnected || !node.parentNode) return;
      const he = dict.get(keys[i]);
      if (!he) return;
      const text = node.nodeValue;
      const wrap = makeWrapper(text);
      wrap.className = 'yt-sent';
      const en = document.createElement('span');
      en.className = 'yt-en';
      en.textContent = keys[i];
      const heEl = document.createElement('span');
      heEl.className = 'yt-he';
      heEl.setAttribute('dir', 'rtl');
      heEl.textContent = he;
      wrap.append(en, heEl);
      const frag = document.createDocumentFragment();
      if (/^\s/.test(text)) frag.appendChild(document.createTextNode(' '));
      frag.appendChild(wrap);
      if (/\s$/.test(text)) frag.appendChild(document.createTextNode(' '));
      node.parentNode.replaceChild(frag, node);
    });
  }

  async function processNodes(nodes) {
    if (!nodes.length || !enabled) return;
    pauseObserver();
    try {
      // work in chunks so long pages show progress quickly
      for (let i = 0; i < nodes.length && enabled; i += 150) {
        const chunk = nodes.slice(i, i + 150);
        if (mode === 'sentence') await processSentenceMode(chunk);
        else await processWordMode(chunk);
      }
    } finally {
      resumeObserver();
    }
  }

  function translatePage() {
    if (!document.body) return;
    return processNodes(collect(document.body));
  }

  function restorePage() {
    pauseObserver();
    document.querySelectorAll('[' + MARK + ']').forEach(w => {
      if (w.__ytOriginal !== undefined) w.replaceWith(document.createTextNode(w.__ytOriginal));
    });
    document.body && document.body.normalize();
  }

  // ---- watch for new content (infinite scroll, SPAs, chat apps...)
  function flush() {
    timer = null;
    const roots = [...pending];
    pending.clear();
    const nodes = [];
    for (const r of roots) if (r.isConnected) nodes.push(...collect(r));
    processNodes([...new Set(nodes)]);
  }
  function onMutations(muts) {
    for (const m of muts) {
      if (m.type === 'characterData') pending.add(m.target);
      for (const n of m.addedNodes) pending.add(n);
    }
    if (pending.size && !timer) timer = setTimeout(flush, 400);
  }
  function resumeObserver() {
    if (!enabled || !document.body) return;
    if (!observer) observer = new MutationObserver(onMutations);
    observer.observe(document.body, { childList: true, subtree: true, characterData: true });
  }
  function pauseObserver() { if (observer) observer.disconnect(); }

  function apply(settings) {
    const newMode = settings.mode || 'word';
    const newEnabled = settings.enabled !== false;
    const changed = newMode !== mode || newEnabled !== enabled;
    if (!changed) return;
    if (enabled) restorePage();
    mode = newMode;
    enabled = newEnabled;
    if (enabled) translatePage();
  }

  chrome.storage.sync.get(['enabled', 'mode'], s => apply({ enabled: s.enabled ?? true, mode: s.mode ?? 'word' }));
  chrome.storage.onChanged.addListener((changes, area) => {
    if (area !== 'sync') return;
    chrome.storage.sync.get(['enabled', 'mode'], s => apply({ enabled: s.enabled ?? true, mode: s.mode ?? 'word' }));
  });
  chrome.runtime.onMessage.addListener(msg => {
    if (msg && msg.type === 'retranslate' && enabled) { restorePage(); translatePage(); }
  });
})();
