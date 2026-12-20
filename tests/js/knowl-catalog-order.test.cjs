const test = require('node:test');
const assert = require('node:assert/strict');
const { orderRows } = require('../../src/KnOwl.WebUI.Shell/wwwroot/js/knowl-catalog-order.js');
const rows = values => values.map((value, ordinal) => ({ values: value, ordinal }));

test('version catalogs put highest semantic versions first even when ascending is requested', () => {
    const items = rows([{ Version: '1.2.0' }, { Version: '2.0.0' }, { Version: '1.10.0' }]);
    assert.deepEqual(orderRows(items, 'Version', false).map(x => x.values.Version), ['2.0.0', '1.10.0', '1.2.0']);
});
test('release versions precede prereleases and prerelease numbers compare numerically', () => {
    const items = rows([{ Version: '2.0.0-beta.2' }, { Version: '2.0.0-beta.10' }, { Version: '2.0.0' }]);
    assert.deepEqual(orderRows(items, 'Version', true).map(x => x.values.Version), ['2.0.0', '2.0.0-beta.10', '2.0.0-beta.2']);
});
test('unnumbered drafts are first with newest drafts above earlier drafts', () => {
    const items = rows([{ Version: 'Draft', Created: '2026-12-18T12:00:00Z' }, { Version: '9.0.0' }, { Version: 'Draft', Created: '2026-12-20T12:00:00Z' }]);
    assert.deepEqual(orderRows(items, 'Version', true).map(x => x.ordinal), [2, 0, 1]);
});
test('filtering preserves the same highest-first version order', () => {
    const items = rows([{ Version: '1.2.0' }, { Version: '3.0.0' }, { Version: '1.10.0' }]).filter(x => x.values.Version.startsWith('1.'));
    assert.deepEqual(orderRows(items, 'Version', true).map(x => x.values.Version), ['1.10.0', '1.2.0']);
});
test('named catalogs default to natural name order without mutating the input', () => {
    const items = rows([{ Name: 'Item 10' }, { Name: 'Item 2' }]);
    assert.deepEqual(orderRows(items, 'Name', false).map(x => x.values.Name), ['Item 2', 'Item 10']);
    assert.equal(items[0].values.Name, 'Item 10');
});
test('chronological catalogs put the newest timestamp first', () => {
    const items = rows([{ Requested: '2026-12-18 12:00:00Z' }, { Requested: '2026-12-20 12:00:00Z' }]);
    assert.deepEqual(orderRows(items, 'Requested', true).map(x => x.ordinal), [1, 0]);
});
