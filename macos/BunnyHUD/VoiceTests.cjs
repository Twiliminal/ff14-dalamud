const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const source = fs.readFileSync(path.join(__dirname, 'bunnyhud-voice.js'), 'utf8');
async function check(mode) {
  const act = [], local = [];
  const bridge = {
    postMessage(m) {
      if (m.action === 'ready') return Promise.resolve(true);
      if (mode === 'throw') throw new Error('unavailable');
      if (mode === 'reject') return Promise.reject(new Error('disconnected'));
      if (mode === 'off') return Promise.resolve(false);
      local.push(m.text);
      return Promise.resolve(true);
    }
  };
  const window = {
    callOverlayHandler: async ({call, text}) => { if (call === 'cactbotSay' && text) act.push(text); },
    webkit: mode === 'stock' ? undefined : { messageHandlers: { bunnyVoice: bridge } }
  };
  const Options = { IsRemoteRaidboss: mode === 'remote', TransformTts: s => s.replace('AOE', '全屏伤害') };
  const context = vm.createContext({window, Options});
  // Re-evaluating a cactbot user file must not install a second speaker.
  vm.runInContext(source, context);
  vm.runInContext(source, context);
  for (const s of ['集合', 'AOE', '', '分散']) {
    await window.callOverlayHandler({call:'cactbotSay', text:Options.TransformTts(s)});
  }
  await new Promise(resolve => setImmediate(resolve));
  const expected = ['集合', '全屏伤害', '分散'];
  assert.deepEqual(local, mode === 'local' ? expected : [], mode);
  assert.deepEqual(act, mode === 'local' ? [] : expected, mode);
}
(async () => {
  for (const mode of ['local','stock','remote','off','throw','reject']) await check(mode);
  console.log('6 speech routing tests passed');
})().catch(error => { console.error(error); process.exitCode = 1; });
