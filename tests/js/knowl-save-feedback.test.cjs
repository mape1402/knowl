const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const root = path.join(__dirname, '../../src/KnOwl.ControlPlane.WebUI/wwwroot/js');
const site = fs.readFileSync(path.join(root, 'site.js'), 'utf8');
const designer = fs.readFileSync(path.join(root, 'buttermorph-knowl-host.js'), 'utf8');

function storage(value = '') {
    const values = new Map(value ? [['knowl-designer-saved', value]] : []);
    return {
        getItem: key => values.get(key) ?? null,
        setItem: (key, value) => values.set(key, value),
        removeItem: key => values.delete(key)
    };
}

function savedPage({ native = '', session = storage(), notifications = true } = {}) {
    const calls = [];
    const document = {
        documentElement: { dataset: { knowlShell: 'zoorce' } },
        querySelector: selector => selector === '[data-knowl-success-message]' && native
            ? { textContent: native } : null,
        querySelectorAll: () => [],
        getElementById: () => null,
        addEventListener() {}
    };
    const window = {
        sessionStorage: session,
        addEventListener() {},
        Zoorce: notifications ? { success: (...args) => calls.push(args) } : undefined
    };
    vm.runInNewContext(site, { window, document });
    return calls;
}

function designerPage(session = storage()) {
    const listeners = new Map();
    const frame = { isConnected: true, contentWindow: {} };
    const window = {
        sessionStorage: session,
        location: { origin: 'https://knowl.test', href: '' },
        ButterMorphHost: { openFrame: () => frame },
        setTimeout() {},
        addEventListener(name, callback) {
            listeners.set(name, [...(listeners.get(name) ?? []), callback]);
        }
    };
    const document = {
        documentElement: { dataset: {} },
        querySelectorAll: () => [],
        querySelector: selector => selector === '[data-buttermorph-redirect-url]'
            ? { getAttribute: () => '/contracts/types/example' } : null,
        addEventListener(name, callback) { if (name === 'DOMContentLoaded') callback(); }
    };
    vm.runInNewContext(designer, { window, document });
    window.KnOwlDesignerHost.openFrame('/designer');
    return {
        session, window,
        async complete(type, origin = window.location.origin) {
            const event = { origin, source: frame.contentWindow, data: { type } };
            for (const listener of listeners.get('message') ?? []) await listener(event);
        }
    };
}

test('a native successful save uses the shared success notification', () => {
    assert.deepEqual(savedPage({ native: '  Command changes saved.  ' }),
        [['Saved', 'Command changes saved.']]);
});

test('designer success is consumed once after navigation', () => {
    const session = storage('Type saved.');
    assert.deepEqual(savedPage({ session }), [['Saved', 'Type saved.']]);
    assert.deepEqual(savedPage({ session }), []);
});

test('a native result takes precedence over an earlier designer notification', () => {
    const session = storage('Type saved.');
    assert.deepEqual(savedPage({ native: 'Event saved.', session }), [['Saved', 'Event saved.']]);
    assert.deepEqual(savedPage({ session }), []);
});

test('a native save still reports success when browser storage is unavailable', () => {
    const session = { getItem() { throw new Error('Storage unavailable'); } };
    assert.deepEqual(savedPage({ native: 'Saved changes.', session }), [['Saved', 'Saved changes.']]);
});

test('an ordinary page load never reports a successful save', () => {
    assert.deepEqual(savedPage(), []);
});

test('optional shared notification assets do not break page initialization', () => {
    assert.deepEqual(savedPage({ native: 'Saved changes.', notifications: false }), []);
});

for (const [type, message] of [
    ['ButterMorphSchemaTypeDesignerSaved', 'Type saved.'],
    ['ButterMorphFieldMetadataDesignerSaved', 'Custom field saved.']
]) {
    test(`${type} carries its confirmed success across the redirect`, async () => {
        const page = designerPage();
        await page.complete(type);
        assert.equal(page.window.location.href, '/contracts/types/example');
        assert.deepEqual(savedPage({ session: page.session }), [['Saved', message]]);
    });
}

test('a foreign-origin completion never redirects or records success', async () => {
    const page = designerPage();
    await page.complete('ButterMorphSchemaTypeDesignerSaved', 'https://foreign.test');
    assert.equal(page.window.location.href, '');
    assert.deepEqual(savedPage({ session: page.session }), []);
});
