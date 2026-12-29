(() => {
    const root = document.querySelector('[data-backend-map]');
    if (!root) return;
    const form = root.querySelector('[data-map-query]');
    const filters = root.querySelector('[data-map-filter]');
    const status = root.querySelector('[data-map-status]');
    const results = root.querySelector('[data-map-results]');
    const detail = root.querySelector('[data-map-detail]');
    const exportButton = root.querySelector('[data-map-export]');
    const base = root.dataset.registryBase.replace(/\/$/, '');
    const segment = value => encodeURIComponent(value);
    let graph = null;
    let displayed = null;
    let requestNumber = 0;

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

    function validGraph(data) {
        if (!data || !Array.isArray(data.nodes) || !Array.isArray(data.edges)) return false;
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
        if (data.root) {
            const rootNode = data.nodes.find(node => data.root.id && sameId(node.id, data.root.id));
            if (!rootNode || ['key', 'versionNumber', 'ownerTeam'].some(key => rootNode[key] !== data.root[key])) return false;
        }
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
            if (!validGraph(data)) throw new Error('Invalid graph');
            graph = data;
            displayed = data;
            render(data);
            status.textContent = data.nodes.length === 1 && data.edges.length === 0 ? 'No relationships recorded for this version.' : 'Showing recorded relationships.';
            exportButton.disabled = false;
        } catch {
            if (serial === requestNumber) status.textContent = 'The map could not be loaded.';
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
