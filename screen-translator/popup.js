const enabledEl = document.getElementById('enabled');
const modeEl = document.getElementById('mode');

chrome.storage.sync.get(['enabled', 'mode'], s => {
  enabledEl.checked = s.enabled ?? true;
  modeEl.value = s.mode ?? 'word';
});
enabledEl.addEventListener('change', () => chrome.storage.sync.set({ enabled: enabledEl.checked }));
modeEl.addEventListener('change', () => chrome.storage.sync.set({ mode: modeEl.value }));

document.getElementById('again').addEventListener('click', async () => {
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
  if (tab) chrome.tabs.sendMessage(tab.id, { type: 'retranslate' }).catch(() => {});
  window.close();
});
document.getElementById('clear').addEventListener('click', () => {
  chrome.runtime.sendMessage({ type: 'clearCache' }, () => {
    document.getElementById('clear').textContent = 'נוקה ✓';
  });
});
