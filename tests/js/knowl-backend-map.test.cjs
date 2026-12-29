const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const source = fs.readFileSync(path.join(__dirname, '../../src/KnOwl.ControlPlane.WebUI/wwwroot/js/backend-map.js'), 'utf8');

function node(tag) {
  return { tag, textContent: '', children: [], events: {}, append(...children) { this.children.push(...children); },
    replaceChildren(...children) { this.children = children; }, addEventListener(name, cb) { this.events[name] = cb; } };
}
function setup(fetch) {
  const form = node('form');
  form.elements = Object.fromEntries(Object.entries({ kind: 'service', key: 'a & b', version: '1', owner: 'team' }).map(([k, value]) => [k, { value }]));
  const status = node('p'), results = node('div'), detail = node('div'), button = node('button');
  const filters = node('form');
  filters.elements = { context: { value: '' }, service: { value: '' }, version: { value: '' } };
  const elements = { '[data-map-query]': form, '[data-map-filter]': filters, '[data-map-status]': status, '[data-map-results]': results, '[data-map-detail]': detail, '[data-map-export]': button };
  const root = { dataset: { registryBase: '/prefix/api/v1/control-plane/registry', documentationBase: '/prefix/docs', eventTemplate: '/prefix/Contracts/Events/Version/11111111-1111-1111-1111-111111111111/versions/22222222-2222-2222-2222-222222222222' }, querySelector: selector => elements[selector] };
  const document = { querySelector: () => root, createElement: node };
  vm.runInNewContext(source, { document, fetch, encodeURIComponent, Blob, URL });
  return { form, filters, status, results, detail, button, submit: () => form.events.submit({ preventDefault() {} }), filter: () => filters.events.submit({ preventDefault() {} }) };
}
const item = { id: { kind: 1, id: 'id-1' }, key: '<script>', versionNumber: '1', ownerTeam: 'team' };

test('loads exact version and renders untrusted values as text', async () => {
  let requested;
  const page = setup(async url => { requested = url; return { ok: true, json: async () => ({ nodes: [item], edges: [] }) }; });
  await page.submit();
  assert.equal(requested, '/prefix/api/v1/control-plane/registry/map/service/a%20%26%20b/versions/1?ownerTeam=team');
  assert.match(page.status.textContent, /No relationships/);
  const nodeButton = page.results.children[0].children[1].children[0].children[0];
  assert.match(nodeButton.textContent, /<script>/);
  nodeButton.events.click();
  assert.match(page.detail.children[0].children[1].textContent, /<script>/);
  assert.equal(page.button.disabled, false);
});

test('unresolved graph cannot be exported or presented as complete', async () => {
  const page = setup(async () => ({ ok: false, status: 409 }));
  await page.submit();
  assert.match(page.status.textContent, /ambiguous or incomplete/);
  assert.equal(page.button.disabled, true);
  assert.equal(page.results.children.length, 0);
});

test('contract drill-down uses both explicit definition and version IDs', async () => {
  const event = { id: { kind: 5, id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa' }, contractDefinitionId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', key: 'placed', versionNumber: '1', ownerTeam: 'team' };
  const page = setup(async () => ({ ok: true, json: async () => ({ nodes: [event], edges: [] }) }));
  await page.submit();
  page.results.children[0].children[1].children[0].children[0].events.click();
  assert.equal(page.detail.children[0].children[3].href, '/prefix/Contracts/Events/Version/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb/versions/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa');
});

test('documentation drill-down uses an explicit page version and escapes its segments', async () => {
  const documented = { ...item, documentation: { spaceKey: 'sales', topicKey: 'api & events', pageKey: 'orders', versionNumber: '2.0' } };
  const page = setup(async () => ({ ok: true, json: async () => ({ nodes: [documented], edges: [] }) }));
  await page.submit();
  page.results.children[0].children[1].children[0].children[0].events.click();
  assert.equal(page.detail.children[0].children[3].href, '/prefix/docs/sales/api%20%26%20events/orders/2.0');
});

test('missing or unsafe documentation identity never becomes a guessed link', async () => {
  for (const documentation of [undefined, { spaceKey: 'sales', topicKey: '..', pageKey: 'orders', versionNumber: '1' },
    { spaceKey: 'sales', topicKey: 'api/other', pageKey: 'orders', versionNumber: '1' },
    { spaceKey: 'sales', topicKey: 'api', pageKey: ' orders ', versionNumber: '1' },
    { spaceKey: 'sales', topicKey: 'api', pageKey: 'orders', versionNumber: 'latest' }]) {
    const page = setup(async () => ({ ok: true, json: async () => ({ nodes: [{ ...item, documentation }], edges: [] }) }));
    await page.submit();
    page.results.children[0].children[1].children[0].children[0].events.click();
    assert.equal(page.detail.children[0].children.length, 3);
  }
});

test('rejects whitespace rather than silently changing an identity', async () => {
  let calls = 0;
  const page = setup(async () => { calls++; });
  page.form.elements.owner.value = ' team ';
  await page.submit();
  assert.equal(calls, 0);
  assert.match(page.status.textContent, /without surrounding spaces/);
});

test('dangling relationships cannot be exported as a complete graph', async () => {
  const page = setup(async () => ({ ok: true, json: async () => ({ nodes: [item], edges: [{ from: item.id, to: { kind: 2, id: 'missing' }, relation: 1 }] }) }));
  await page.submit();
  assert.match(page.status.textContent, /could not be loaded/);
  assert.equal(page.button.disabled, true);
  assert.equal(page.results.children.length, 0);
});

test('filters follow explicit ownership and do not choose an ambiguous service version', async () => {
  const context = { id: { kind: 0, id: 'ctx' }, key: 'sales', versionNumber: '1', ownerTeam: 'domain' };
  const service = { id: { kind: 1, id: 'svc' }, key: 'orders', versionNumber: '1', ownerTeam: 'team' };
  const service2 = { id: { kind: 1, id: 'svc2' }, key: 'orders', versionNumber: '2', ownerTeam: 'team' };
  const graph = { root: context, nodes: [context, service, service2], edges: [
    { from: context.id, to: service.id, relation: 0 }, { from: context.id, to: service2.id, relation: 0 }
  ] };
  const page = setup(async () => ({ ok: true, json: async () => graph }));
  await page.submit();
  page.filters.elements.context.value = 'sales';
  page.filters.elements.service.value = 'orders';
  page.filter();
  assert.match(page.status.textContent, /multiple versions/);
  assert.equal(page.button.disabled, true);
  page.filters.elements.service.value = '';
  page.filters.elements.version.value = '2';
  page.filter();
  assert.equal(page.results.children[0].children[1].children.length, 1);
  assert.match(page.results.children[0].children[1].children[0].children[0].textContent, /orders @ 2/);
});

test('a slow earlier request cannot overwrite a later result', async () => {
  let finish;
  const page = setup(url => url.includes('/old/') ? new Promise(resolve => { finish = resolve; }) : Promise.resolve({ ok: false, status: 404 }));
  page.form.elements.key.value = 'old';
  const first = page.submit();
  page.form.elements.key.value = 'new';
  await page.submit();
  finish({ ok: true, json: async () => ({ nodes: [item], edges: [] }) });
  await first;
  assert.match(page.status.textContent, /No exact version/);
  assert.equal(page.button.disabled, true);
});
