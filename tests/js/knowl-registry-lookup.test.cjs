const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const source = fs.readFileSync(path.join(__dirname, '../../src/KnOwl.ControlPlane.WebUI/wwwroot/js/registry-lookup.js'), 'utf8');

function setup(kind, values, response) {
  let callback, request;
  const result = { textContent: '', replaceChildren(node) { this.children = node.children; this.textContent = ''; } };
  const elements = Object.fromEntries(Object.entries(values).map(([key, value]) => [key, { value }]));
  const form = { dataset: { registryForm: kind }, elements, addEventListener(_, f) { callback = f; } };
  const root = { dataset: { registryBase: '/mounted/api/v1/control-plane/registry' }, querySelectorAll() { return [form]; }, querySelector() { return result; } };
  const document = { querySelector() { return root; }, createElement(tag) { return { tag, children: [], textContent: '', append(...nodes) { this.children.push(...nodes); } }; } };
  vm.runInNewContext(source, { document, fetch: async url => { request = url; return response; }, encodeURIComponent });
  return { result, request: () => request, submit: async () => callback({ preventDefault() {} }) };
}

test('context lookup preserves mount path and renders returned values as text', async () => {
  const p = setup('context', { contextKey: ' stock & sales ', versionNumber: '1.0.0' }, { ok: true, json: async () => ({ key: '<script>', versionNumber: '1.0.0', ownerTeam: 'inventory', lifecycle: 2, id: 'context-1' }) });
  await p.submit();
  assert.equal(p.request(), '/mounted/api/v1/control-plane/registry/contexts/stock%20%26%20sales/versions/1.0.0');
  assert.equal(p.result.children[1].textContent, '<script>');
  assert.equal(p.result.children[7].textContent, 'Active');
});

test('missing and ambiguous owners are presented without guessing', async () => {
  const values = { contractType: 'event', contractKey: 'stock', versionNumber: '1.0.0' };
  for (const [status, expected] of [[404, 'No exact match was found.'], [409, 'Ownership is ambiguous or inconsistent.'], [403, 'You do not have access to the registry.']]) {
    const p = setup('owner', values, { ok: false, status });
    await p.submit();
    assert.equal(p.result.textContent, expected);
  }
});

test('owner lookup shows the declared service and context versions', async () => {
  const p = setup('owner', { contractType: 'command', contractKey: 'stock', versionNumber: '1.0.0' }, { ok: true, json: async () => ({ contractKey: 'stock', versionNumber: '1.0.0', ownerTeam: 'team', boundedContext: { key: 'supply', versionNumber: '2.0.0' }, service: { key: 'ledger' } }) });
  await p.submit();
  assert.equal(p.request(), '/mounted/api/v1/control-plane/registry/contracts/command/stock/versions/1.0.0/owner');
  assert.equal(p.result.children[9].textContent, '2.0.0');
  assert.equal(p.result.children[11].textContent, 'ledger');
});

test('service lookup shows the declared owner and environments', async () => {
  const p = setup('service', { contextId: 'ctx', serviceKey: 'ledger', versionNumber: '2.0.0' }, { ok: true, json: async () => ({ key: 'ledger', versionNumber: '2.0.0', ownerTeam: 'inventory', lifecycle: 3, boundedContextId: 'ctx', environmentIds: ['one', 'two'] }) });
  await p.submit();
  assert.equal(p.request(), '/mounted/api/v1/control-plane/registry/contexts/ctx/services/ledger/versions/2.0.0');
  assert.equal(p.result.children[5].textContent, 'inventory');
  assert.equal(p.result.children[7].textContent, 'Deprecated');
  assert.equal(p.result.children[11].textContent, 'one, two');
});

test('capability lookup surfaces every provider and unassigned capabilities', async () => {
  const values = { capabilityKey: 'reserve', versionNumber: '1.0.0' };
  const p = setup('capability', values, { ok: true, json: async () => ({ key: 'reserve', versionNumber: '1.0.0', ownerTeam: 'product', maturity: 'stable', hasMultipleProviders: true, isOrphan: false, providers: [{ key: 'alpha', versionNumber: '1.0', ownerTeam: 'team-a', boundedContextId: 'ctx' }, { key: 'beta', versionNumber: '2.0', ownerTeam: 'team-b', boundedContextId: 'ctx' }] }) });
  await p.submit();
  assert.equal(p.request(), '/mounted/api/v1/control-plane/registry/capabilities/reserve/versions/1.0.0');
  assert.equal(p.result.children[9].textContent, 'Multiple providers');
  assert.match(p.result.children[11].textContent, /alpha @ 1\.0/);
  assert.match(p.result.children[13].textContent, /beta @ 2\.0/);
  const orphan = setup('capability', values, { ok: true, json: async () => ({ key: 'reserve', versionNumber: '1.0.0', ownerTeam: 'product', maturity: 'stable', isOrphan: true, providers: [] }) });
  await orphan.submit();
  assert.equal(orphan.result.children[9].textContent, 'No providers registered');
});
