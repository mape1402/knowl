const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const source = fs.readFileSync(path.join(__dirname, '../../src/KnOwl.ControlPlane.WebUI/wwwroot/js/backend-map.js'), 'utf8');

function node(tag) {
  return { tag, textContent: '', children: [], events: {}, append(...children) { this.children.push(...children); },
    replaceChildren(...children) { this.children = children; this.textContent = ""; }, addEventListener(name, cb) { this.events[name] = cb; } };
}
function setup(fetch) {
  const form = node('form');
  form.elements = Object.fromEntries(Object.entries({ kind: 'service', key: 'a & b', version: '1', owner: 'team' }).map(([k, value]) => [k, { value }]));
  const status = node('p'), results = node('div'), detail = node('div'), button = node('button');
  const comparison = node('form'), compareButton = node('button'), report = node('div');
  comparison.elements = { observations: { value: '[]' } };
  const filters = node('form');
  filters.elements = { context: { value: '' }, service: { value: '' }, version: { value: '' } };
  const elements = { '[data-map-reconcile]': comparison, '[data-map-compare]': compareButton, '[data-map-reconciliation]': report, '[data-map-query]': form, '[data-map-filter]': filters, '[data-map-status]': status, '[data-map-results]': results, '[data-map-detail]': detail, '[data-map-export]': button };
  const root = { dataset: { registryBase: '/prefix/api/v1/control-plane/registry', documentationTemplate: '/prefix/documentation/spaces/11111111-1111-1111-1111-111111111111/topics/22222222-2222-2222-2222-222222222222/pages/33333333-3333-3333-3333-333333333333/versions/44444444-4444-4444-4444-444444444444/view', eventTemplate: '/prefix/Contracts/Events/Version/11111111-1111-1111-1111-111111111111/versions/22222222-2222-2222-2222-222222222222' }, querySelector: selector => elements[selector] };
  let exported;
  const document = { querySelector: () => root, createElement: tag => ({ ...node(tag), click() {} }) };
  const URL = { createObjectURL(blob) { exported = blob; return 'blob:test'; }, revokeObjectURL() {} };
  vm.runInNewContext(source, { document, fetch, encodeURIComponent, Blob, URL });
  return { comparison, compareButton, report, compare: () => comparison.events.submit({ preventDefault() {} }), exported: () => exported, form, filters, status, results, detail, button, submit: () => form.events.submit({ preventDefault() {} }), filter: () => filters.events.submit({ preventDefault() {} }) };
}
const item = { id: { kind: 1, id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1' }, key: 'a & b', versionNumber: '1', ownerTeam: 'team' };

test('loads exact version and renders untrusted values as text', async () => {
  let requested;
  const unsafe = { ...item, key: '<script>' };
  const page = setup(async url => { requested = url; return { ok: true, json: async () => ({ root: unsafe, nodes: [unsafe], edges: [] }) }; });
  page.form.elements.key.value = unsafe.key;
  await page.submit();
  assert.equal(requested, '/prefix/api/v1/control-plane/registry/map/service/%3Cscript%3E/versions/1?ownerTeam=team');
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
  const page = setup(async () => ({ ok: true, json: async () => ({ root: event, nodes: [event], edges: [] }) }));
  page.form.elements.kind.value = 'event';
  page.form.elements.key.value = event.key;
  await page.submit();
  page.results.children[0].children[1].children[0].children[0].events.click();
  assert.equal(page.detail.children[0].children[3].href, '/prefix/Contracts/Events/Version/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb/versions/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa');
});

const doc = {
  spaceId: '22222222-2222-2222-2222-222222222222', topicId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
  pageId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', versionId: 'cccccccc-cccc-cccc-cccc-cccccccccccc',
  title: 'Orders', versionNumber: '1'
};

test('all linked versions retain their hierarchy in drill-down and filtered export', async () => {
  const documentation = [doc, { ...doc, versionId: 'dddddddd-dddd-dddd-dddd-dddddddddddd', versionNumber: '2' }];
  const page = setup(async () => ({ ok: true, json: async () => ({ root: { ...item, documentation }, nodes: [{ ...item, documentation }], edges: [] }) }));
  await page.submit();
  page.filter();
  page.results.children[0].children[1].children[0].children[0].events.click();
  const rows = page.detail.children[0].children.slice(3);
  assert.equal(rows.length, 2);
  documentation.forEach((ref, i) => {
    assert.equal(rows[i].children[0].href, '/prefix/documentation/spaces/' + ref.spaceId +
      '/topics/' + ref.topicId + '/pages/' + ref.pageId + '/versions/' + ref.versionId + '/view');
  });
  page.button.events.click();
  assert.deepEqual(JSON.parse(await page.exported().text()).nodes[0].documentation, documentation);
});

test('absent, restricted or malformed references do not create guessed links', async () => {
  for (const documentation of [undefined, [], [null], [{ ...doc, pageId: '..' }], [{ ...doc, versionId: 'latest' }]]) {
    const page = setup(async () => ({ ok: true, json: async () => ({ root: { ...item, documentation }, nodes: [{ ...item, documentation }], edges: [] }) }));
    await page.submit();
    page.results.children[0].children[1].children[0].children[0].events.click();
    const row = page.detail.children[0].children[3];
    if (documentation?.length) assert.equal(row.children[0].textContent, 'Documentation unavailable');
    else assert.equal(row.textContent, 'No documentation linked');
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
  const page = setup(async () => ({ ok: true, json: async () => ({ nodes: [item], edges: [{ from: item.id, to: { kind: 2, id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa5' }, relation: 1 }] }) }));
  await page.submit();
  assert.match(page.status.textContent, /could not be loaded/);
  assert.equal(page.button.disabled, true);
  assert.equal(page.results.children.length, 0);
});

test('filters follow explicit ownership and do not choose an ambiguous service version', async () => {
  const context = { id: { kind: 0, id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2' }, key: 'sales', versionNumber: '1', ownerTeam: 'domain' };
  const service = { id: { kind: 1, id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3' }, key: 'orders', versionNumber: '1', ownerTeam: 'team' };
  const service2 = { id: { kind: 1, id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa4' }, key: 'orders', versionNumber: '2', ownerTeam: 'team' };
  const graph = { root: service, nodes: [context, service, service2], edges: [
    { from: context.id, to: service.id, relation: 0 }, { from: context.id, to: service2.id, relation: 0 }
  ] };
  const page = setup(async () => ({ ok: true, json: async () => graph }));
  page.form.elements.key.value = service.key;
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
  const old = { ...item, key: 'old' };
  finish({ ok: true, json: async () => ({ root: old, nodes: [old], edges: [] }) });
  await first;
  assert.match(page.status.textContent, /No exact version/);
  assert.equal(page.button.disabled, true);
});

test('ambiguous identities and incomplete ownership cannot reach review exports', async () => {
  for (const graph of [
    { nodes: [item, { ...item, ownerTeam: 'other' }] },
    { nodes: [{ ...item, ownerTeam: '  ' }] },
    { nodes: [{ ...item, versionNumber: '1 ' }] },
    { nodes: [item], root: { ...item, key: 'other' } },
    { nodes: [item], edges: [{ from: item.id, to: item.id, relation: 7 }] },
    { nodes: [{ ...item, id: { ...item.id, kind: 8 } }] },
    { nodes: [{ ...item, id: { ...item.id, id: '00000000-0000-0000-0000-000000000000' } }] }
  ]) {
    const page = setup(async () => ({ ok: true, json: async () => ({ root: item, edges: [], ...graph }) }));
    await page.submit();
    page.filter();
    assert.equal(page.button.disabled, true);
    assert.equal(page.results.children.length, 0);
    page.button.events.click();
    assert.equal(page.exported(), undefined);
  }
});

test('a version filter disambiguates a service without choosing a default version', async () => {
  const second = { ...item, id: { ...item.id, id: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb' }, versionNumber: '2' };
  const page = setup(async () => ({ ok: true, json: async () => ({ root: item, nodes: [item, second], edges: [] }) }));
  await page.submit();
  page.filters.elements.service.value = item.key;
  page.filters.elements.version.value = '2';
  page.filter();
  assert.equal(page.button.disabled, false);
  page.button.events.click();
  assert.deepEqual(JSON.parse(await page.exported().text()).nodes, [second]);
});

const observedChild = {
  from: { kind: 7, id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1' }, relation: 6,
  to: { kind: 7, id: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2' }
};

test('comparison surfaces unknown children and preserves the designed map', async () => {
  let posted;
  const original = { root: item, nodes: [item], edges: [] };
  const page = setup(async (url, request) => {
    if (!request.method) return { ok: true, json: async () => original };
    assert.equal(url, '/prefix/api/v1/control-plane/registry/map/reconcile');
    posted = JSON.parse(request.body);
    return { ok: true, json: async () => ({ matched: [], drift: [{ observation: observedChild, reasons: [1, 3] }] }) };
  });
  await page.submit();
  page.comparison.elements.observations.value = JSON.stringify([observedChild]);
  await page.compare();
  assert.deepEqual(posted.query, { kind: 1, key: 'a & b', versionNumber: '1', ownerTeam: 'team' });
  assert.match(page.report.children[0].textContent, /1 observed relationships need attention/);
  assert.match(page.report.children[1].children[0].textContent, /Unknown target version, Unlinked child/);
  page.button.events.click();
  assert.deepEqual(JSON.parse(await page.exported().text()), original);
});

test('comparison does not treat missing observations as proof of no drift', async () => {
  const page = setup(async (_, request) => ({ ok: true, json: async () => request.method ? { matched: [], drift: [] } : { root: item, nodes: [item], edges: [] } }));
  await page.submit();
  await page.compare();
  assert.equal(page.report.children[0].textContent, 'No runtime observations supplied.');
});

test('comparison rejects missing or invented observations in a response', async () => {
  for (const report of [{ matched: [], drift: [] }, { matched: [observedChild, observedChild], drift: [] },
    { matched: [], drift: [{ observation: observedChild, reasons: [] }] }]) {
    const page = setup(async (_, request) => ({ ok: true, json: async () => request.method ? report : { root: item, nodes: [item], edges: [] } }));
    await page.submit();
    page.comparison.elements.observations.value = JSON.stringify([observedChild]);
    await page.compare();
    assert.match(page.report.textContent, /Provide valid observations/);
  }
});

test('editing the loaded identity invalidates an in-flight comparison', async () => {
  let release;
  const page = setup(async (_, request) => {
    if (!request.method) return { ok: true, json: async () => ({ root: item, nodes: [item], edges: [] }) };
    return new Promise(resolve => { release = resolve; });
  });
  await page.submit();
  const pending = page.compare();
  page.form.events.input();
  release({ ok: true, json: async () => ({ matched: [], drift: [] }) });
  await pending;
  assert.equal(page.report.children.length, 0);
  assert.equal(page.report.textContent, '');
  assert.equal(page.compareButton.disabled, true);
});

test('comparison denies invalid identities before sending and reports denied access', async () => {
  let posts = 0;
  const page = setup(async (_, request) => {
    if (!request.method) return { ok: true, json: async () => ({ root: item, nodes: [item], edges: [] }) };
    posts++;
    return { ok: false, status: 403 };
  });
  await page.submit();
  page.comparison.elements.observations.value = JSON.stringify([{ ...observedChild, from: { kind: 7, id: '' } }]);
  await page.compare();
  assert.equal(posts, 0);
  page.comparison.elements.observations.value = JSON.stringify([observedChild]);
  await page.compare();
  assert.match(page.report.textContent, /do not have access/);
});

test('preserves the prefix and escaped exact key when a matching root is returned', async () => {
  let requested;
  const page = setup(async url => { requested = url; return { ok: true, json: async () => ({ root: item, nodes: [item], edges: [] }) }; });
  await page.submit();
  assert.equal(requested, '/prefix/api/v1/control-plane/registry/map/service/a%20%26%20b/versions/1?ownerTeam=team');
  assert.equal(page.button.disabled, false);
  assert.equal(page.compareButton.disabled, false);
});

const invalidRoots = {
  missing: () => ({ nodes: [item], edges: [] }),
  kind: () => { const other = { ...item, id: { ...item.id, kind: 5 } }; return { root: other, nodes: [other], edges: [] }; },
  key: () => { const other = { ...item, key: 'other-service' }; return { root: other, nodes: [other], edges: [] }; },
  version: () => { const other = { ...item, versionNumber: '99' }; return { root: other, nodes: [other], edges: [] }; },
  owner: () => { const other = { ...item, ownerTeam: 'other-team' }; return { root: other, nodes: [other], edges: [] }; },
  absentNode: () => ({ root: item, nodes: [], edges: [] }),
  duplicateNode: () => ({ root: item, nodes: [item, item], edges: [] }),
  ambiguousIdentity: () => ({ root: item, nodes: [item, { ...item, id: { ...item.id, id: 'cccccccc-cccc-cccc-cccc-cccccccccccc' } }], edges: [] })
};
for (const [name, invalid] of Object.entries(invalidRoots)) {
  test('root ' + name + ' prevents rendering, export and comparison', async () => {
    let requests = 0;
    const page = setup(async () => { requests++; return { ok: true, json: async () => invalid() }; });
    await page.submit();
    assert.equal(page.button.disabled, true);
    assert.equal(page.compareButton.disabled, true);
    assert.equal(page.results.children.length, 0);
    page.button.events.click();
    assert.equal(page.exported(), undefined);
    await page.compare();
    assert.equal(requests, 1);
  });
}
