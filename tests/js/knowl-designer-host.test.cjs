const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const source = fs.readFileSync('src/KnOwl.ControlPlane.WebUI/wwwroot/js/buttermorph-knowl-host.js', 'utf8');

function host() {
  const handlers = [], pending = [], frames = [];
  let nativeFrame;
  const library = {
    mode: null, closeCalls: 0,
    setThemeMode(mode) { this.mode = mode; },
    openFrame(url, settings) {
      if (nativeFrame) nativeFrame.isConnected = false;
      const frame = { url, settings, isConnected: true, contentWindow: {} };
      Object.defineProperty(frame, 'contentDocument', { get() { assert.fail('KnOwl must not inspect or modify the native popup document'); } });
      frame.classList = { add() { assert.fail('KnOwl must not restyle the native popup frame'); } };
      frame.closest = () => assert.fail('KnOwl must not replace the native popup container');
      frames.push(frame); nativeFrame = frame;
      return frame;
    },
    closeFrame() { this.closeCalls++; if (nativeFrame) nativeFrame.isConnected = false; }
  };
  const window = {
    location: { origin: 'https://local.test', href: '' },
    ButterMorphHost: library,
    addEventListener(name, callback, capture) { handlers.push({ name, callback, capture }); },
    setTimeout(callback) { pending.push(callback); }
  };
  const document = {
    documentElement: { dataset: { knowlTheme: 'dark' } },
    addEventListener() {},
    getElementById() { assert.fail('Native popup integration must not access a replacement host dialog'); }
  };
  vm.runInNewContext(source, { window, document });
  return {
    api: window.KnOwlDesignerHost, library, frames,
    message(sourceWindow, origin = window.location.origin, dispose = true) {
      const event = { origin, source: sourceWindow, data: { type: 'ButterMorphPayloadSchemaDesignerSaved' } };
      for (const handler of handlers.filter(h => h.name === 'message' && h.capture)) handler.callback(event);
      if (dispose) library.closeFrame();
      return event;
    },
    flush() { while (pending.length) pending.shift()(); }
  };
}

test('opening delegates the unchanged URL and options to the native ButterMorph popup', () => {
  const p = host(), options = { title: 'Event schema', width: 1280, height: 840 };
  const frame = p.api.openFrame('/designer?popup=true', options);
  assert.equal(frame, p.frames[0]);
  assert.equal(frame.url, '/designer?popup=true');
  assert.equal(frame.settings, options);
  assert.equal(p.library.mode, 'dark');
  assert.equal(p.library.closeCalls, 0);
});

test('page callbacks can consume a validated completion after native popup disposal', () => {
  const p = host(), frame = p.api.openFrame('/designer');
  const event = p.message(frame.contentWindow);
  assert.equal(frame.isConnected, false);
  assert.equal(p.api.isActiveMessage(event), true);
  p.flush();
  assert.equal(p.api.isActiveMessage(event), false);
  assert.equal(p.library.closeCalls, 1);
});

test('foreign-origin completions cannot update KnOwl capture state', () => {
  const p = host(), frame = p.api.openFrame('/designer');
  assert.equal(p.api.isActiveMessage(p.message(frame.contentWindow, 'https://foreign.test', false)), false);
});

test('unrelated windows cannot update KnOwl capture state', () => {
  const p = host();
  p.api.openFrame('/designer');
  assert.equal(p.api.isActiveMessage(p.message({}, undefined, false)), false);
});

test('a completion queued after native cancellation is ignored', () => {
  const p = host(), frame = p.api.openFrame('/designer');
  p.library.closeFrame();
  assert.equal(p.api.isActiveMessage(p.message(frame.contentWindow, undefined, false)), false);
});

test('a pending earlier completion cannot revoke a newly opened native popup', () => {
  const p = host(), first = p.api.openFrame('/first');
  p.message(first.contentWindow);
  const next = p.api.openFrame('/second');
  p.flush();
  assert.equal(next.isConnected, true);
  assert.equal(p.api.isActiveMessage(p.message(next.contentWindow)), true);
});
