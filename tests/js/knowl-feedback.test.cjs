const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../src/KnOwl.WebUI.Shell/wwwroot/js/knowl-feedback.js'), 'utf8');

function page({ shared = true, fallbackAnswer = false, requestSubmit = true, inMenu = false } = {}) {
  const listeners = new Map();
  const form = {
    dataset: {}, submissions: 0,
    getAttribute(name) { return ({ 'data-confirm-title': 'Review change', 'data-confirm-message': '<b>Keep this literal</b>', 'data-confirm-label': 'Deactivate' })[name]; },
    addEventListener(name, callback) { listeners.set(name, callback); },
    submit() { this.submissions++; }
  };
  const menuTrigger = {};
  const submitter = { name: 'action', value: 'deactivate', closest() { return inMenu ? { querySelector() { return menuTrigger; } } : null; } };
  const dispatch = () => {
    const event = { submitter, defaultPrevented: false, preventDefault() { this.defaultPrevented = true; } };
    listeners.get('submit')(event);
    if (!event.defaultPrevented) form.submissions++;
    return event;
  };
  if (requestSubmit) form.requestSubmit = button => { assert.equal(button, submitter); dispatch(); };
  const dialogListeners = new Map();
  const confirm = { addEventListener(name, callback) { this.click = callback; } };
  const title = {}, message = {};
  const dialog = {
    hidden: true,
    querySelector(selector) { return selector.includes('message') ? message : confirm; },
    addEventListener(name, callback) { dialogListeners.set(name, callback); },
    open(source) { this.hidden = false; this.opener = source; },
    close() { this.hidden = true; dialogListeners.get('zoorce:dialog:close')(); }
  };
  vm.runInNewContext(source, {
    document: { getElementById(id) { return shared ? (id.endsWith('-title') ? title : dialog) : null; }, querySelectorAll() { return [form]; } },
    window: { confirm: () => fallbackAnswer }
  });
  return { form, dialog, confirm, message, title, submitter, menuTrigger, dispatch };
}

test('opening and dismissing a shared confirmation never submits a native form', () => {
  const p = page();
  assert.equal(p.dispatch().defaultPrevented, true);
  assert.equal(p.dialog.hidden, false);
  assert.equal(p.dialog.opener, p.submitter);
  assert.equal(p.message.textContent, '<b>Keep this literal</b>');
  p.dialog.close();
  p.confirm.click();
  assert.equal(p.form.submissions, 0);
});

test('confirmation resumes the original submitter exactly once without reopening', () => {
  const p = page();
  p.dispatch();
  p.confirm.click();
  p.confirm.click();
  assert.equal(p.form.submissions, 1);
  assert.equal(p.dialog.hidden, true);
  assert.equal(p.form.dataset.statusConfirmed, undefined);
});

test('a menu action restores the visible menu trigger while keeping its native submitter', () => {
  const p = page({ inMenu: true });
  p.dispatch();
  assert.equal(p.dialog.opener, p.menuTrigger);
  p.confirm.click();
  assert.equal(p.form.submissions, 1);
});

test('a host without requestSubmit still posts only after explicit confirmation', () => {
  const p = page({ requestSubmit: false });
  p.dispatch();
  assert.equal(p.form.submissions, 0);
  p.confirm.click();
  assert.equal(p.form.submissions, 1);
});

for (const answer of [false, true]) {
  test(`a host without shared dialog assets honors native confirmation ${answer}`, () => {
    const p = page({ shared: false, fallbackAnswer: answer });
    p.dispatch();
    assert.equal(p.form.submissions, Number(answer));
  });
}
