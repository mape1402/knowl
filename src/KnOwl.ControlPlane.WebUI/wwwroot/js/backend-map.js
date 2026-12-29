(() => {
    const root = document.querySelector('[data-backend-map]');
    if (!root) return;
    const form = root.querySelector('[data-map-query]');
    const status = root.querySelector('[data-map-status]');
    const results = root.querySelector('[data-map-results]');
    const detail = root.querySelector('[data-map-detail]');
    const exportButton = root.querySelector('[data-map-export]');
    const base = root.dataset.registryBase.replace(/\/$/, '');
    const segment = value => encodeURIComponent(value);
    let graph = null;
    let requestNumber = 0;

    function textElement(tag, text) {
        const node = document.createElement(tag);
        node.textContent = text;
        return node;
    }

    function describe(node) {
        return `${node.key} @ ${node.versionNumber} · ${node.ownerTeam}`;
    }

    function validGraph(data) {
        if (!data || !Array.isArray(data.nodes) || !Array.isArray(data.edges)) return false;
        if (data.nodes.some(node => !node || !node.id || node.id.id == null || node.id.kind == null ||
            !node.key || !node.versionNumber || !node.ownerTeam)) return false;
        return data.edges.every(edge => edge && edge.from && edge.to && edge.relation != null &&
            data.nodes.some(node => node.id.kind === edge.from.kind && node.id.id === edge.from.id) &&
            data.nodes.some(node => node.id.kind === edge.to.kind && node.id.id === edge.to.id));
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
                detail.replaceChildren(panel);
            });
            item.append(button);
            list.append(item);
        }
        container.append(list, textElement('h2', 'Recorded relationships'));
        const relations = document.createElement('ul');
        const types = ['Contains', 'Provides', 'Exposes', 'Produces', 'Consumes', 'Depends on'];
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

    form.addEventListener('submit', async event => {
        event.preventDefault();
        const serial = ++requestNumber;
        graph = null;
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
            render(data);
            status.textContent = data.nodes.length === 1 && data.edges.length === 0 ? 'No relationships recorded for this version.' : 'Showing recorded relationships.';
            exportButton.disabled = false;
        } catch {
            if (serial === requestNumber) status.textContent = 'The map could not be loaded.';
        }
    });

    exportButton.addEventListener('click', () => {
        if (!graph) return;
        const url = URL.createObjectURL(new Blob([JSON.stringify(graph, null, 2)], { type: 'application/json' }));
        const link = document.createElement('a');
        link.href = url;
        link.download = 'backend-map.json';
        link.click();
        URL.revokeObjectURL(url);
    });
})();
