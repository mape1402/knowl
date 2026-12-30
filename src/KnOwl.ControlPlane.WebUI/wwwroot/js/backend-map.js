(() => {
    const root = document.querySelector('[data-backend-map]');
    if (!root) return;
    const form = root.querySelector('[data-map-query]');
    const filters = root.querySelector('[data-map-filter]');
    const status = root.querySelector('[data-map-status]');
    const results = root.querySelector('[data-map-results]');
    const detail = root.querySelector('[data-map-detail]');
    const exportButton = root.querySelector('[data-map-export]');
    const reconciliationForm = root.querySelector('[data-map-reconcile]');
    const compareButton = root.querySelector('[data-map-compare]');
    const reconciliation = root.querySelector('[data-map-reconciliation]');
    const base = root.dataset.registryBase.replace(/\/$/, '');
    const segment = value => encodeURIComponent(value);
    let graph = null;
    let displayed = null;
    let requestNumber = 0;
    let comparisonNumber = 0;
    let loadedQuery = null;

    function clearComparison() {
        comparisonNumber++;
        reconciliation?.replaceChildren();
    }

    form.addEventListener('input', () => {
        requestNumber++;
        loadedQuery = null;
        clearComparison();
        if (compareButton) compareButton.disabled = true;
    });

    function textElement(tag, text) {
        const node = document.createElement(tag);
        node.textContent = text;
        return node;
    }

    function describe(node) {
        return `${node.key} @ ${node.versionNumber} · ${node.ownerTeam}`;
    }

    const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
    const validId = id => typeof id === 'string' && guid.test(id) && id !== '00000000-0000-0000-0000-000000000000';

    function contractLink(node) {
        const template = node.id.kind === 5 ? root.dataset.eventTemplate : node.id.kind === 6 ? root.dataset.commandTemplate : null;
        if (!template || !validId(node.contractDefinitionId) || !validId(node.id.id)) return null;
        const link = textElement('a', 'Open contract version');
        link.href = template.replace('11111111-1111-1111-1111-111111111111', node.contractDefinitionId)
            .replace('22222222-2222-2222-2222-222222222222', node.id.id);
        return link;
    }

    function documentationLink(reference) {
        const template = root.dataset.documentationTemplate;
        if (!reference || !template) return null;
        const ids = [reference.spaceId, reference.topicId, reference.pageId, reference.versionId];
        if (ids.some(id => !validId(id))) return null;
        const link = textElement('a', reference.title + ' @ ' + reference.versionNumber);
        link.href = template.replace(/([1-4])\1{7}-\1{4}-\1{4}-\1{4}-\1{12}/g, (_, digit) => ids[Number(digit) - 1]);
        return link;
    }

    function validGraph(data, query) {
        if (!data?.root?.id || !Array.isArray(data.nodes) || !Array.isArray(data.edges)) return false;
        const exact = value => typeof value === 'string' && value.length > 0 && value.trim() === value;
        const knownKind = kind => Number.isInteger(kind) && kind >= 0 && kind <= 7;
        const identities = new Set();
        for (const node of data.nodes) {
            if (!knownKind(node?.id?.kind) || !validId(node.id.id) ||
                ![node.key, node.versionNumber, node.ownerTeam].every(exact)) return false;
            const identity = node.id.kind + ':' + node.id.id.toLowerCase();
            if (identities.has(identity)) return false;
            identities.add(identity);
        }
        const roots = data.nodes.filter(node => sameId(node.id, data.root.id));
        const requested = data.nodes.filter(node => node.id.kind === query.kind && node.key === query.key &&
            node.versionNumber === query.versionNumber && node.ownerTeam === query.ownerTeam);
        if (roots.length !== 1 || requested.length !== 1 || ['key', 'versionNumber', 'ownerTeam'].some(key => roots[0][key] !== data.root[key]) ||
            data.root.id.kind !== query.kind || data.root.key !== query.key ||
            data.root.versionNumber !== query.versionNumber || data.root.ownerTeam !== query.ownerTeam) return false;
        return data.edges.every(edge => edge && edge.from && edge.to &&
            Number.isInteger(edge.relation) && edge.relation >= 0 && edge.relation <= 6 &&
            data.nodes.some(node => sameId(node.id, edge.from)) &&
            data.nodes.some(node => sameId(node.id, edge.to)));
    }

    function render(data) {
        const container = document.createElement('div');
        container.append(textElement('h2', 'Recorded versions'));
        const list = document.createElement('ul');
        for (const node of data.nodes) {
            const item = document.createElement('li');
            const button = textElement('button', describe(node));
            button.type = 'button';
            button.addEventListener('click', () => {
                const panel = document.createElement('div');
                panel.append(textElement('h3', 'Version details'), textElement('p', describe(node)),
                    textElement('p', `Type: ${String(node.id.kind)} · Identity: ${node.id.id}`));
                const link = contractLink(node);
                if (link) panel.append(link);
                const documents = node.documentation || [];
                if (!documents.length) panel.append(textElement('p', 'No documentation linked'));
                for (const reference of documents) {
                    const row = document.createElement('p');
                    row.append(documentationLink(reference) || textElement('span', 'Documentation unavailable'));
                    panel.append(row);
                }
                detail.replaceChildren(panel);
            });
            item.append(button);
            list.append(item);
        }
        container.append(list, textElement('h2', 'Recorded relationships'));
        const relations = document.createElement('ul');
        const types = ['Contains', 'Provides', 'Exposes', 'Produces', 'Consumes', 'Depends on', 'Calls child'];
        const findNode = id => data.nodes.find(node => node.id.kind === id.kind && node.id.id === id.id);
        for (const edge of data.edges) {
            const from = findNode(edge.from);
            const to = findNode(edge.to);
            const relation = types[edge.relation] || String(edge.relation);
            relations.append(textElement('li', `${from ? describe(from) : 'Unknown version'} — ${relation} → ${to ? describe(to) : 'Unknown version'}`));
        }
        if (data.edges.length === 0) relations.append(textElement('li', 'No relationships recorded.'));
        container.append(relations);
        results.replaceChildren(container);
    }

    function sameId(left, right) { return left.kind === right.kind && left.id === right.id; }

    function applyFilters() {
        if (!graph) return;
        const context = filters.elements.context.value;
        const service = filters.elements.service.value;
        const version = filters.elements.version.value;
        if ([context, service, version].some(value => value !== value.trim())) {
            status.textContent = 'Filter values must not have surrounding spaces.';
            displayed = null; exportButton.disabled = true; results.replaceChildren(); detail.replaceChildren();
            return;
        }
        let candidates = graph.nodes;
        function narrow(key, kind) {
            if (!key) return true;
            let matches = candidates.filter(node => node.id.kind === kind && node.key === key);
            if (matches.length > 1 && version) matches = matches.filter(node => node.versionNumber === version);
            if (matches.length !== 1) {
                status.textContent = matches.length ? 'The filter matches multiple versions; choose an exact root.' : 'No recorded version matches this filter.';
                return false;
            }
            const selected = [matches[0].id];
            for (let i = 0; i < selected.length; i++) {
                for (const edge of graph.edges) {
                    if (!sameId(edge.from, selected[i]) || selected.some(id => sameId(id, edge.to))) continue;
                    if (candidates.some(node => sameId(node.id, edge.to))) selected.push(edge.to);
                }
            }
            candidates = candidates.filter(node => selected.some(id => sameId(id, node.id)));
            return true;
        }
        if (!narrow(context, 0) || !narrow(service, 1)) {
            displayed = null;
            exportButton.disabled = true;
            results.replaceChildren(); detail.replaceChildren();
            return;
        }
        if (version) candidates = candidates.filter(node => node.versionNumber === version);
        const edges = graph.edges.filter(edge => candidates.some(node => sameId(node.id, edge.from)) && candidates.some(node => sameId(node.id, edge.to)));
        displayed = { root: graph.root && candidates.some(node => sameId(node.id, graph.root.id)) ? graph.root : null, nodes: candidates, edges };
        detail.replaceChildren();
        render(displayed);
        status.textContent = candidates.length ? 'Showing filtered recorded versions.' : 'No recorded version matches this filter.';
        exportButton.disabled = false;
    }

    filters.addEventListener('submit', event => { event.preventDefault(); applyFilters(); });

    form.addEventListener('submit', async event => {
        event.preventDefault();
        const serial = ++requestNumber;
        loadedQuery = null;
        clearComparison();
        if (compareButton) compareButton.disabled = true;
        graph = null;
        displayed = null;
        exportButton.disabled = true;
        results.replaceChildren();
        detail.replaceChildren();
        const { kind, key, version, owner } = form.elements;
        const values = [kind.value, key.value, version.value, owner.value];
        if (values.some(value => !value || value !== value.trim())) {
            status.textContent = 'Provide an exact type, key, version and owner without surrounding spaces.';
            return;
        }
        status.textContent = 'Loading map…';
        try {
            const url = `${base}/map/${segment(values[0])}/${segment(values[1])}/versions/${segment(values[2])}?ownerTeam=${segment(values[3])}`;
            const response = await fetch(url, { headers: { Accept: 'application/json' } });
            if (serial !== requestNumber) return;
            if (!response.ok) {
                status.textContent = response.status === 404 ? 'No exact version was found.' :
                    response.status === 409 ? 'The map contains an ambiguous or incomplete identity or owner.' :
                    response.status === 401 || response.status === 403 ? 'You do not have access to the map.' : 'The map could not be loaded.';
                return;
            }
            const data = await response.json();
            if (serial !== requestNumber) return;
            const query = { kind: { service: 1, capability: 2, api: 3, event: 5, command: 6, orchestration: 7 }[values[0]],
                key: values[1], versionNumber: values[2], ownerTeam: values[3] };
            if (!validGraph(data, query)) throw new Error('Invalid graph');
            graph = data;
            loadedQuery = query;
            if (compareButton) compareButton.disabled = false;
            displayed = data;
            render(data);
            status.textContent = data.nodes.length === 1 && data.edges.length === 0 ? 'No relationships recorded for this version.' : 'Showing recorded relationships.';
            exportButton.disabled = false;
        } catch {
            if (serial === requestNumber) status.textContent = 'The map could not be loaded.';
        }
    });

    const knownIdentity = id => id && Number.isInteger(id.kind) && id.kind >= 0 && id.kind <= 7 && validId(id.id);
    const validObservation = edge => edge && knownIdentity(edge.from) && knownIdentity(edge.to) &&
        Number.isInteger(edge.relation) && edge.relation >= 0 && edge.relation <= 6 &&
        (edge.relation !== 6 || (edge.from.kind === 7 && edge.to.kind === 7));
    const edgeKey = edge => JSON.stringify([edge.from.kind, edge.from.id.toLowerCase(), edge.relation,
        edge.to.kind, edge.to.id.toLowerCase()]);
    reconciliationForm?.addEventListener('input', clearComparison);
    reconciliationForm?.addEventListener('submit', async event => {
        event.preventDefault();
        if (!loadedQuery || !graph) return;
        const query = loadedQuery;
        const serial = ++comparisonNumber;
        reconciliation.replaceChildren();
        try {
            const observations = JSON.parse(reconciliationForm.elements.observations.value);
            if (!Array.isArray(observations) || !observations.every(validObservation)) throw new Error('Invalid observations');
            const expected = new Set(observations.map(edgeKey));
            reconciliation.textContent = 'Comparing runtime observations…';
            const response = await fetch(`${base}/map/reconcile`, {
                method: 'POST', headers: { Accept: 'application/json', 'Content-Type': 'application/json' },
                body: JSON.stringify({ query, observations })
            });
            if (serial !== comparisonNumber || query !== loadedQuery) return;
            if (!response.ok) {
                reconciliation.textContent = response.status === 401 || response.status === 403 ? 'You do not have access to compare observations.' :
                    response.status === 404 ? 'The loaded inventory version is no longer available.' :
                    response.status === 409 ? 'The inventory version is ambiguous or incomplete.' : 'The observations could not be compared.';
                return;
            }
            const report = await response.json();
            if (serial !== comparisonNumber || query !== loadedQuery) return;
            if (!Array.isArray(report?.matched) || !Array.isArray(report.drift) ||
                !report.matched.every(validObservation) || report.drift.some(item => !validObservation(item?.observation) ||
                    !Array.isArray(item.reasons) || !item.reasons.length || item.reasons.some(r => !Number.isInteger(r) || r < 0 || r > 3)))
                throw new Error('Incomplete comparison');
            const returned = [...report.matched, ...report.drift.map(item => item.observation)].map(edgeKey);
            if (returned.length !== expected.size || new Set(returned).size !== returned.length || returned.some(key => !expected.has(key)))
                throw new Error('Inconsistent observations');
            const reasons = ['Unknown source version', 'Unknown target version', 'Undeclared relationship', 'Unlinked child'];
            const identity = id => {
                const node = graph.nodes.find(node => sameId(node.id, id));
                return node ? describe(node) : `Unknown version ${id.id}`;
            };
            const rows = report.drift.map(item => textElement('li',
                `${identity(item.observation.from)} → ${identity(item.observation.to)} · ${item.reasons.map(r => reasons[r]).join(', ')}`));
            const list = document.createElement('ul');
            list.append(...rows);
            reconciliation.replaceChildren(textElement('p', observations.length ?
                `${report.matched.length} matched observations. ${report.drift.length} observed relationships need attention.` :
                'No runtime observations supplied.'), list);
        } catch {
            if (serial === comparisonNumber && query === loadedQuery)
                reconciliation.textContent = 'Provide valid observations with explicit version identities, or retry the comparison.';
        }
    });

    exportButton.addEventListener('click', () => {
        if (!displayed) return;
        const url = URL.createObjectURL(new Blob([JSON.stringify(displayed, null, 2)], { type: 'application/json' }));
        const link = document.createElement('a');
        link.href = url;
        link.download = 'backend-map.json';
        link.click();
        URL.revokeObjectURL(url);
    });
})();
