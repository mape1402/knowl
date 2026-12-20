const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../src/KnOwl.Runtime.WebUI/wwwroot/js/knowl-runtime-connections.js'), 'utf8');

test('a compact menu preserves its visible opener without reopening the closed action panel', () => {
  const p = page();
  const trigger = { clicks: 0, click() { this.clicks++; } };
  const panel = { hidden: true };
  const menu = { querySelector(selector) { return selector === '[data-knowl-menu-trigger]' ? trigger : selector === '[data-knowl-menu-popover]' ? panel : null; } };
  p.opener.closest = selector => selector === '[data-knowl-menu]' ? menu : null;
  p.open();
  assert.equal(p.modal.opener, trigger);
  assert.equal(trigger.clicks, 0);
});

function page(existing = null) {
  const nodes = new Map(), requests = [], notifications = [];
  const element = id => {
    if (!nodes.has(id)) nodes.set(id, {
      id, value: '', hidden: true, dataset: {}, handlers: {}, attributes: {}, valid: true,
      addEventListener(name, fn) { this.handlers[name] = fn; },
      querySelectorAll() { return []; }, closest() { return null; }, matches() { return true; },
      setAttribute(name, value) { this.attributes[name] = value; }, removeAttribute(name) { delete this.attributes[name]; },
      reportValidity() { return this.valid; },
      open(opener) { this.hidden = false; this.opener = opener; },
      close() { this.hidden = true; this.handlers['zoorce:dialog:close']?.(); },
      click() { return this.handlers.click?.({ stopPropagation() {}, preventDefault() {} }); }
    });
    return nodes.get(id);
  };
  const opener = element('new-connection'), modal = element('controlPlaneWizardModal');
  if (existing) {
    const card = element('existing-card');
    card.dataset = { ...existing, enabled: String(existing.isEnabled), canCheckConnection: 'true' };
    opener.closest = selector => selector === '[data-control-plane-card]' ? card : null;
  }
  const wizardRoot = element('runtime-connection-wizard');
  const next = element('next'), back = element('back');
  let currentStep = 'basic', snapshot = [], responseOverride = null, reloads = 0;
  const wizard = {
    currentStepId: () => currentStep,
    applySnapshot(value) {
      if (value.currentStepId) currentStep = value.currentStepId;
      if (value.steps?.length) snapshot = value.steps;
      next.disabled = snapshot.find(step => step.id === currentStep)?.state === 'Error';
      back.disabled = currentStep === 'basic';
    },
    commit(id) { currentStep = id; return true; }
  };
  wizardRoot.querySelector = selector => selector === '[data-z-wizard-next]' ? next : back;
  const radios = ['Push', 'Pull', 'Hybrid'].map(value => ({ value, checked: value === 'Hybrid', handlers: {}, addEventListener(name, fn) { this.handlers[name] = fn; } }));
  modal.querySelectorAll = () => radios;
  modal.querySelector = () => radios.find(radio => radio.checked);
  const document = {
    activeElement: element('unrelated-focus'), getElementById: element,
    querySelectorAll: selector => selector === '.js-open-control-plane-wizard' ? [opener] : []
  };
  let savedNode = { id: 'fixture-node', name: 'Fixture', key: 'fixture', distributionMode: 'Hybrid', status: 'Pending', isEnabled: false, inboundCredentialStatus: 'Missing', outboundCredentialStatus: 'Missing', ...existing };
  const fetch = async (action, options) => {
    requests.push({ action, body: options.body });
    if (responseOverride) return responseOverride(action, options);
    savedNode = { ...savedNode, name: element('controlPlaneNameInput').value, key: element('controlPlaneKeyInput').value, distributionMode: radios.find(radio => radio.checked)?.value };
    return { ok: true, text: async () => JSON.stringify({ designNodeId: savedNode.id, node: savedNode, credentialsJson: 'generated-test-package', credentialsBase64: 'generated-test-base64' }) };
  };
  vm.runInNewContext(source, {
    document, window: { ZoorceWizards: { get: () => wizard }, Zoorce: { info: (...args) => notifications.push(args), danger: (...args) => notifications.push(args) }, location: { reload() { reloads++; } } },
    fetch, FormData: class { constructor(form) { this.form = form.id; } }, navigator: { clipboard: { writeText: async () => {} } }
  });
  const action = async (name = 'next', targetStepId = null, isBackward = false) => wizardRoot.handlers['zoorce:wizard:request-action']({ preventDefault() {}, detail: { action: name, targetStepId, isBackward } });
  return {
    element, opener, modal, wizardRoot, next, back, requests, notifications,
    get step() { return currentStep; }, get snapshot() { return snapshot; },
    get reloads() { return reloads; },
    open() { opener.click(); element('controlPlaneNameInput').value = 'Fixture'; element('controlPlaneKeyInput').value = 'fixture'; },
    action,
    mode(value) { radios.forEach(radio => { radio.checked = radio.value === value; }); radios.find(radio => radio.checked).handlers.change({ target: { value } }); },
    response(value) { responseOverride = value; }
  };
}

test('invalid native Basic data cannot send a request or advance', async () => {
  const p = page(); p.open(); p.element('controlPlaneBasicForm').valid = false;
  await p.action();
  assert.equal(p.requests.length, 0);
  assert.equal(p.step, 'basic');
  assert.equal(p.next.disabled, false);
});

test('a rejected save retains attempted values and permits retry', async () => {
  const p = page(); p.open();
  p.response(async () => ({ ok: false, text: async () => JSON.stringify({ message: 'Duplicate key.' }) }));
  await p.action();
  assert.equal(p.step, 'basic');
  assert.equal(p.element('controlPlaneKeyInput').value, 'fixture');
  assert.equal(p.next.disabled, false);
  assert.equal(p.notifications.at(-1)[1], 'Duplicate key.');
});

test('Basic data is saved before the policy step becomes current', async () => {
  const p = page(); p.open(); await p.action();
  assert.equal(p.requests[0].body.form, 'controlPlaneBasicForm');
  assert.equal(p.step, 'policy');
  assert.equal(p.snapshot.find(step => step.id === 'policy').isNavigable, true);
});

test('in-flight forward requests are serialized', async () => {
  const p = page(); p.open(); let release;
  p.response(() => new Promise(resolve => { release = resolve; }));
  const pending = p.action(); await p.action();
  assert.equal(p.requests.length, 1);
  release({ ok: true, text: async () => JSON.stringify({ designNodeId: 'fixture-node', node: { id: 'fixture-node', distributionMode: 'Hybrid' } }) });
  await pending;
  assert.equal(p.step, 'policy');
  assert.equal(p.next.disabled, false);
});

for (const [mode, expected] of [['Push', ['basic', 'policy', 'runtimeCredentials']], ['Pull', ['basic', 'policy', 'controlPlaneCredentials']], ['Hybrid', ['basic', 'policy', 'runtimeCredentials', 'controlPlaneCredentials']]]) {
  test(`${mode} keeps its eligible credential steps and blocks missing credentials`, async () => {
    const p = page(); p.open(); await p.action(); p.mode(mode); await p.action();
    assert.deepEqual(Array.from(p.snapshot.filter(step => step.isVisible), step => step.id), expected);
    const credentialStep = p.step, count = p.requests.length;
    await p.action('finish');
    assert.equal(p.step, credentialStep);
    assert.equal(p.requests.length, count);
    assert.equal(p.modal.hidden, false);
  });
}

test('opening a dialog records the actual opener before wizard focus changes', () => {
  const p = page(); p.open();
  assert.equal(p.modal.opener, p.opener);
});

test('a native menu action closes its popover and restores a visible trigger', () => {
  const p = page(), menu = p.element('menu'), trigger = p.element('menu-trigger'), popover = p.element('popover');
  popover.hidden = false;
  menu.querySelector = selector => selector === '[data-z-menu-trigger]' ? trigger : popover;
  trigger.click = () => { popover.hidden = true; };
  p.opener.closest = selector => selector === '[data-z-dropdown-menu]' ? menu : null;
  p.open();
  assert.equal(popover.hidden, true);
  assert.equal(p.modal.opener, trigger);
});

test('generated credential presentation clears both representations on close', async () => {
  const p = page(); p.open(); await p.action();
  await p.element('controlPlaneGenerateCredentialsButton').click();
  assert.equal(p.element('runtimeGeneratedJson').value, 'generated-test-package');
  assert.equal(p.element('runtimeGeneratedCredentialsModal').opener, p.element('controlPlaneGenerateCredentialsButton'));
  p.element('runtimeGeneratedCredentialsModal').close();
  assert.equal(p.element('runtimeGeneratedJson').value, '');
  assert.equal(p.element('runtimeGeneratedBase64').value, '');
});

test('repeated credential generation cannot rotate twice while a request is pending', async () => {
  const p = page(); p.open(); await p.action(); let release;
  p.response(() => new Promise(resolve => { release = resolve; }));
  const button = p.element('controlPlaneGenerateCredentialsButton');
  const first = button.click(); await button.click();
  assert.equal(p.requests.length, 2);
  release({ ok: true, text: async () => JSON.stringify({ designNodeId: 'fixture-node', credentialsJson: 'single-test-package' }) });
  await first;
  assert.equal(p.element('runtimeGeneratedJson').value, 'single-test-package');
  assert.equal(button.attributes['aria-busy'], undefined);
});

test('invalid imported content remains editable with inline feedback', async () => {
  const p = page(); p.open(); await p.action();
  p.element('controlPlaneCredentialsJson').value = 'invalid-test-package';
  p.response(async () => ({ ok: false, text: async () => JSON.stringify({ message: 'Invalid package.' }) }));
  const form = p.element('controlPlaneImportCredentialForm');
  await form.handlers.submit({ preventDefault() {}, stopPropagation() {}, currentTarget: form });
  assert.equal(p.element('controlPlaneCredentialsJson').value, 'invalid-test-package');
  assert.equal(p.element('runtime-credential-import-error').textContent, 'Invalid package.');
  assert.equal(p.element('runtime-credential-import-error').hidden, false);
});

test('closing the wizard does not submit or change credentials', async () => {
  const p = page(); p.open(); await p.action('cancel');
  assert.equal(p.modal.hidden, true);
  assert.equal(p.requests.length, 0);
  assert.equal(p.reloads, 0);
});

test('closing after a persisted edit refreshes cards before reopening', async () => {
  const p = page(); p.open(); await p.action(); await p.action('cancel');
  assert.equal(p.reloads, 1);
  assert.equal(p.requests.length, 1);
});

test('a failed verification reports feedback and leaves the ready connection in its Verify panel', async () => {
  const p = page({ id: 'ready-fixture', name: 'Ready fixture', key: 'ready-fixture', distributionMode: 'Pull', status: 'Enabled', isEnabled: true,
    inboundCredentialStatus: 'Missing', outboundCredentialStatus: 'Active', endpointBaseUri: 'http://fixture.invalid', remoteRuntimeNodeId: 'remote-fixture' });
  p.open(); await p.action(); await p.action(); await p.action();
  assert.equal(p.step, 'verify');
  p.response(async () => ({ ok: true, text: async () => JSON.stringify({ succeeded: false, message: 'Connection unavailable.' }) }));
  await p.element('controlPlaneValidateButton').click();
  assert.equal(p.notifications.at(-1)[1], 'Connection unavailable.');
  assert.equal(p.step, 'verify');
  assert.equal(p.modal.hidden, false);
});
