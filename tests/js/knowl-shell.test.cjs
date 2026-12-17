const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const rootPath = path.join(__dirname, '../..');
const bootstrap = fs.readFileSync(path.join(rootPath, 'src/KnOwl.WebUI.Shell/Pages/Shared/_KnOwlThemeBootstrap.cshtml'), 'utf8').match(/<script>([\s\S]*?)<\/script>/)[1];
const bridge = fs.readFileSync(path.join(rootPath, 'src/KnOwl.WebUI.Shell/wwwroot/js/knowl-shell.js'), 'utf8');

function bootstrapPage(mode, preferences, blocked = false) {
  const root = { dataset: { zoorceTheme: mode } };
  const values = new Map(Object.entries(preferences));
  const localStorage = {
    getItem(key) { if (blocked) throw new Error('Storage denied'); return values.get(key) ?? null; },
    setItem(key, value) { if (blocked) throw new Error('Storage denied'); values.set(key, value); }
  };
  vm.runInNewContext(bootstrap, { document: { documentElement: root }, localStorage });
  return { root, values };
}

test('an existing canonical preference takes precedence over the legacy mode', () => {
  const page = bootstrapPage('light', { 'zoorce-theme': 'light', knowlThemeMode: 'dark' });
  assert.equal(page.root.dataset.knowlTheme, 'light');
  assert.equal(page.values.get('zoorce-theme'), 'light');
});

test('a valid legacy mode migrates once when the canonical preference is absent', () => {
  const page = bootstrapPage('light', { knowlThemeMode: 'dark' });
  assert.equal(page.root.dataset.zoorceTheme, 'dark');
  assert.equal(page.values.get('zoorce-theme'), 'dark');
  assert.equal(page.values.get('knowlThemeMode'), 'dark');
});

test('an invalid canonical preference can be replaced by a valid legacy preference', () => {
  const page = bootstrapPage('light', { 'zoorce-theme': 'invalid', knowlThemeMode: 'dark' });
  assert.equal(page.root.dataset.zoorceTheme, 'dark');
  assert.equal(page.values.get('zoorce-theme'), 'dark');
});

test('malformed legacy values leave the configured mode intact', () => {
  const page = bootstrapPage('dark', { knowlThemeMode: 'invalid' });
  assert.equal(page.root.dataset.knowlTheme, 'dark');
  assert.equal(page.values.has('zoorce-theme'), false);
});

test('blocked storage preserves first render and transitional mode attributes', () => {
  const page = bootstrapPage('dark', {}, true);
  assert.equal(page.root.dataset.knowlShell, 'zoorce');
  assert.equal(page.root.dataset.knowlTheme, 'dark');
  assert.equal(page.root.dataset.bsTheme, 'dark');
});

function bridgePage() {
  const root = { dataset: { zoorceTheme: 'dark' }, style: {} };
  const listeners = new Map();
  const events = [];
  const embeddedModes = [];
  const label = {}, icon = {};
  const control = { attributes: {}, setAttribute(key, value) { this.attributes[key] = value; }, querySelector(selector) { return selector === 'span' ? label : icon; } };
  const document = {
    documentElement: root,
    querySelectorAll(selector) { return selector === '[data-knowl-create-host]' ? [] : [control]; },
    addEventListener(type, callback) { listeners.set(type, [...(listeners.get(type) ?? []), callback]); },
    dispatchEvent(event) { events.push(event); for (const callback of listeners.get(event.type) ?? []) callback(event); }
  };
  const Event = class { constructor(type, options) { this.type = type; this.detail = options.detail; } };
  const window = {
    ButterMorphHost: { setThemeMode(mode) { embeddedModes.push(mode); } },
    Zoorce: { setTheme(mode) { root.dataset.zoorceTheme = mode; document.dispatchEvent(new Event('zoorce:theme-change', { detail: { mode } })); } }
  };
  class Element { closest(selector) { return selector === '[data-theme-toggle]' ? control : null; } }
  vm.runInNewContext(bridge, { document, window, CustomEvent: Event, Element });
  return { root, document, Event, events, embeddedModes, control, label, icon, click() { document.dispatchEvent({type:'click',target:new Element()}); } };
}

test('one shared lifecycle change synchronizes embedded tools and legacy consumers once', () => {
  const page = bridgePage();
  page.root.dataset.zoorceTheme = 'light';
  page.document.dispatchEvent(new page.Event('zoorce:theme-change', {detail:{mode:'light'}}));
  assert.equal(page.root.dataset.knowlTheme, 'light');
  assert.equal(page.root.dataset.bsTheme, 'light');
  assert.deepEqual(page.embeddedModes, ['dark','light']);
  assert.equal(page.events.filter(event => event.type === 'knowl:theme-change').length, 2);
});

test('the reader theme control delegates to the shared lifecycle without its own storage state', () => {
  const page = bridgePage();
  page.click();
  assert.equal(page.root.dataset.zoorceTheme, 'light');
  assert.equal(page.label.textContent, 'Dark');
  assert.equal(page.icon.className, 'bi bi-moon-stars');
  assert.equal(page.control.attributes['aria-pressed'], 'false');
  assert.deepEqual(page.embeddedModes, ['dark','light']);
});
