// cactbot user file for BunnyHUD. Other overlay clients continue to use ACT.
(() => {
  const bridge = window.webkit?.messageHandlers?.bunnyVoice;
  if (!bridge?.postMessage || typeof window.callOverlayHandler !== 'function' ||
      Options.IsRemoteRaidboss || Options.TransformTts?.bunnyVoice) return;
  const previous = Options.TransformTts;
  const transform = function (value) {
    const text = typeof previous === 'function' ? previous.call(this, value) : value;
    if (typeof text !== 'string' || !text.trim() || text.length > 256) return text;
    const fallback = () => window.callOverlayHandler({ call: 'cactbotSay', text });
    try {
      const pending = bridge.postMessage({ action: 'say', text });
      pending.then(accepted => { if (!accepted) fallback(); }, fallback).catch(() => {});
      // cactbot still completes its normal call. IINACT ignores empty speech.
      return '';
    } catch {
      return text;
    }
  };
  transform.bunnyVoice = true;
  Options.TransformTts = transform;
  bridge.postMessage({ action: 'ready' }).catch(() => {});
})();
