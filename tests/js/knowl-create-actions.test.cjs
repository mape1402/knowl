const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const source = fs.readFileSync(path.join(__dirname, '../../src/KnOwl.WebUI.Shell/wwwroot/js/knowl-create-actions.js'), 'utf8');

function createAction(attributes) {
  const values = new Map(Object.entries(attributes));
  const buttonValues = new Map();
  const classes = [];
  const button = { classList: { add(...items) { classes.push(...items); } }, setAttribute(name, value) { buttonValues.set(name, value); } };
  const host = {
    get attributes() { return [...values].map(([name, value]) => ({ name, value })); },
    querySelector() { return button; },
    getAttribute(name) { return values.get(name); },
    removeAttribute(name) { values.delete(name); }
  };
  vm.runInNewContext(source, { document: { querySelectorAll() { return [host]; } } });
  return { values, buttonValues, classes };
}

test('the native dialog binds the final actionable element instead of an obsolete host', () => {
  const result = createAction({ 'data-knowl-create-host': '', 'data-z-dialog-open': '#environmentModal', 'aria-controls': 'environmentModal' });
  assert.equal(result.buttonValues.get('data-z-dialog-open'), '#environmentModal');
  assert.equal(result.buttonValues.get('aria-controls'), 'environmentModal');
  assert.equal(result.values.has('data-z-dialog-open'), false);
});

test('runtime wizard classes and mode are available before native workflow initialization', () => {
  const result = createAction({ 'data-knowl-create-host': '', 'data-knowl-create-class': 'js-open-runtime-wizard', 'data-mode': 'new' });
  assert.deepEqual(result.classes, ['js-open-runtime-wizard']);
  assert.equal(result.buttonValues.get('data-mode'), 'new');
});
