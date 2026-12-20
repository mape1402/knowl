const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../src/KnOwl.ControlPlane.WebUI/wwwroot/js/buttermorph-knowl-host.js'), 'utf8');

function host() {
  const handlers = new Map(), documentHandlers = new Map(), pending = [], frames = [];
  const opener = {}, title = {}, closeControl = { focus() { this.focused = true; } }, themeControl = { focus() { this.focused = true; } };
  const container = { frame: null, replaceChildren(frame = null) { this.frame = frame; } };
  const dialogHandlers = new Map();
  const dialog = {
    hidden: true, querySelector(selector) { return selector === '[data-knowl-designer-frame-container]' ? container : selector === '[data-theme-toggle]' ? themeControl : closeControl; },
    addEventListener(name, callback) { dialogHandlers.set(name, callback); },
    open(source) { this.hidden = false; this.opener = source; },
    close() { this.hidden = true; dialogHandlers.get('zoorce:dialog:close')(); },
    contains() { return true; }
  };
  const library = {
    closeCalls: 0, mode: '',
    openFrame(url, options) {
      const originalDialog = { removed: false, remove() { this.removed = true; } };
      const frame = { url, options, contentWindow: {}, classList: { add() {} }, addEventListener(name, callback) { this[name] = callback; }, closest() { return originalDialog; }, originalDialog };
      frames.push(frame);
      return frame;
    },
    closeFrame() { this.closeCalls++; assert.ok(container.frame, 'Session cleanup must run while the library frame is still attached'); },
    setThemeMode(mode) { this.mode = mode; }
  };
  const window = { location: { origin: 'https://local.test' }, ButterMorphHost: library,
    setTimeout(callback) { pending.push(callback); },
    addEventListener(name, callback) { const values = handlers.get(name) || []; values.push(callback); handlers.set(name, values); } };
  const document = { activeElement: opener, documentElement: { dataset: { knowlTheme: 'dark' } },
    getElementById(id) { return id === 'knowl-frame-styles-source' ? { href: 'https://local.test/_content/KnOwl.ControlPlane.WebUI/css/knowl-buttermorph-frame.css?v=immutable' } : id.endsWith('-title') ? title : dialog; },
    addEventListener(name, callback) { documentHandlers.set(name, callback); }
  };
  vm.runInNewContext(source, { window, document, Set });
  const message = (source, origin = window.location.origin) => {
    const event = { origin, source, data: { type: 'ButterMorphSchemaTypeDesignerSaved' } };
    for (const callback of handlers.get('message')) callback(event);
    return event;
  };
  return { api: window.KnOwlDesignerHost, library, container, dialog, title, opener, frames, closeControl, themeControl,
    message, flush() { while (pending.length) pending.shift()(); } };
}

test('the shared host composes the library frame without replacing its identity or options', () => {
  const p = host(), settings = { title: '<Literal type>', width: 1280 };
  const frame = p.api.openFrame('/designer?context=type%3Anew&popup=true', settings);
  assert.equal(p.container.frame, frame);
  assert.equal(frame.url, '/designer?context=type%3Anew&popup=true');
  assert.equal(frame.options, settings);
  assert.equal(p.title.textContent, '<Literal type>');
  assert.equal(p.dialog.opener, p.opener);
  assert.equal(frame.originalDialog.removed, true);
  assert.equal(p.library.mode, 'dark');
});

test('cancellation delegates session cleanup before detaching the library frame', () => {
  const p = host();
  p.api.openFrame('/designer');
  p.dialog.close();
  assert.equal(p.library.closeCalls, 1);
  assert.equal(p.container.frame, null);
});

test('foreign or stale completion messages cannot close the active designer', () => {
  const p = host(), frame = p.api.openFrame('/designer');
  p.message({}, 'https://local.test');
  p.message(frame.contentWindow, 'https://foreign.test');
  p.flush();
  assert.equal(p.dialog.hidden, false);
  assert.equal(p.library.closeCalls, 0);
});

test('completion remains available to page callbacks before shared dialog disposal', () => {
  const p = host(), frame = p.api.openFrame('/designer');
  const event = p.message(frame.contentWindow);
  assert.equal(p.api.isActiveMessage(event), true);
  assert.equal(p.dialog.hidden, false);
  p.flush();
  assert.equal(p.dialog.hidden, true);
  assert.equal(p.library.closeCalls, 1);
  assert.equal(p.api.isActiveMessage(event), false);
});

test('a delayed completion cannot dispose a newly opened designer', () => {
  const p = host(), frame = p.api.openFrame('/first');
  p.message(frame.contentWindow);
  const next = p.api.openFrame('/second');
  p.flush();
  assert.equal(p.dialog.hidden, false);
  assert.equal(p.container.frame, next);
  assert.equal(p.library.closeCalls, 1);
});

function editorKeyboard(p) {
  const control = { tabIndex: 0, getClientRects: () => [{}] };
  const editor = {
    activeElement: control, nested: false, defaultView: { getComputedStyle: () => ({ visibility: 'visible' }) },
    querySelectorAll(selector) { return selector.startsWith('[aria-modal') ? (this.nested ? [{ hidden: false, getClientRects: () => [{}] }] : []) : [control]; },
    addEventListener(name, callback) { this[name] = callback; }
  };
  const frame = p.api.openFrame('/designer');
  frame.contentDocument = editor;
  frame.load();
  return { editor, key(key, shiftKey = false) { const event = { key, shiftKey, preventDefault() { this.defaultPrevented = true; } }; editor.keydown(event); return event; } };
}

test('embedded editor receives one KnOwl stylesheet without changing native dialog controls', () => {
  const p = host(), styles = [];
  const editor = {
    head: { append(element) { styles.push(element); } },
    getElementById(id) { return styles.find(element => element.id === id); },
    createElement(tag) { return { tag }; },
    addEventListener() {}
  };
  const frame = p.api.openFrame('/designer');
  frame.contentDocument = editor;
  frame.load();
  frame.load();
  assert.equal(styles.length, 1);
  assert.equal(styles[0].tag, 'link');
  assert.equal(styles[0].rel, 'stylesheet');
  assert.equal(styles[0].href, 'https://local.test/_content/KnOwl.ControlPlane.WebUI/css/knowl-buttermorph-frame.css?v=immutable');
});

test('iframe tab boundaries return to shared header controls', () => {
  const p = host(), keyboard = editorKeyboard(p);
  assert.equal(keyboard.key('Tab').defaultPrevented, true);
  assert.equal(p.closeControl.focused, true);
  assert.equal(keyboard.key('Tab', true).defaultPrevented, true);
  assert.equal(p.closeControl.focused, true);
});

test('payload capture hides KnOwl version metadata without adding a lifecycle field', () => {
  const p = host(), versionField = { hidden: false };
  const version = { value: 'host-loaded-value', type: 'text', parentElement: versionField };
  const editor = {
    getElementById(id) { return id === 'SchemaVersion' ? version : null; },
    createElement() { assert.fail('Capture must not invent a State/Draft control'); },
    addEventListener() {}
  };
  const frame = p.api.openFrame('/buttermorph/payload-schema/designer?context=event%3Anew');
  frame.src = frame.url;
  frame.contentDocument = editor;
  frame.load();
  assert.equal(versionField.hidden, true);
  assert.equal(version.type, 'hidden');
  assert.equal(version.value, 'host-loaded-value');
});

test('iframe Escape respects a nested editor dialog before dismissing the host', () => {
  const p = host(), keyboard = editorKeyboard(p);
  keyboard.editor.nested = true;
  keyboard.key('Escape');
  assert.equal(p.dialog.hidden, false);
  keyboard.editor.nested = false;
  keyboard.key('Escape');
  assert.equal(p.dialog.hidden, true);
  assert.equal(p.library.closeCalls, 1);
});
