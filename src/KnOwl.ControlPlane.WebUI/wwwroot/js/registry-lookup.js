(() => {
    const root = document.querySelector('[data-registry-lookup]');
    if (!root) return;
    const base = root.dataset.registryBase.replace(/\/$/, '');
    const segment = value => encodeURIComponent(value.trim());
    const lifecycle = value => ({ 1: 'Planned', 2: 'Active', 3: 'Deprecated', 4: 'Retired' })[value] || value;
    const paths = {
        context: f => `/contexts/${segment(f.contextKey.value)}/versions/${segment(f.versionNumber.value)}`,
        service: f => `/contexts/${segment(f.contextId.value)}/services/${segment(f.serviceKey.value)}/versions/${segment(f.versionNumber.value)}`,
        owner: f => `/contracts/${segment(f.contractType.value)}/${segment(f.contractKey.value)}/versions/${segment(f.versionNumber.value)}/owner`,
        capability: f => `/capabilities/${segment(f.capabilityKey.value)}/versions/${segment(f.versionNumber.value)}`
    };
    const lines = {
        context: x => [['Context', x.key], ['Version', x.versionNumber], ['Owner team', x.ownerTeam], ['Lifecycle', lifecycle(x.lifecycle)], ['Context ID', x.id]],
        service: x => [['Service', x.key], ['Version', x.versionNumber], ['Owner team', x.ownerTeam], ['Lifecycle', lifecycle(x.lifecycle)], ['Context ID', x.boundedContextId], ['Environment IDs', (x.environmentIds || []).join(', ')]],
        owner: x => [['Contract', x.contractKey], ['Version', x.versionNumber], ['Owner team', x.ownerTeam], ['Context', x.boundedContext?.key], ['Context version', x.boundedContext?.versionNumber], ['Service', x.service?.key || 'Context-owned']],
        capability: x => [['Capability', x.key], ['Version', x.versionNumber], ['Owner team', x.ownerTeam], ['Maturity', x.maturity],
            ['Providers', x.isOrphan ? 'No providers registered' : x.hasMultipleProviders ? 'Multiple providers' : 'One provider'],
            ...(x.providers || []).map(p => ['Provider', `${p.key} @ ${p.versionNumber} · ${p.ownerTeam} · context ${p.boundedContextId}`])]
    };
    root.querySelectorAll('[data-registry-form]').forEach(form => {
        const kind = form.dataset.registryForm;
        const result = root.querySelector(`[data-registry-result="${kind}"]`);
        form.addEventListener('submit', async event => {
            event.preventDefault();
            result.textContent = 'Searching…';
            try {
                const response = await fetch(base + paths[kind](form.elements), { headers: { Accept: 'application/json' } });
                if (!response.ok) {
                    result.textContent = response.status === 404 ? 'No exact match was found.' :
                        response.status === 409 ? 'Ownership is ambiguous or inconsistent.' :
                        response.status === 401 || response.status === 403 ? 'You do not have access to the registry.' : 'The registry could not be searched.';
                    return;
                }
                const entries = lines[kind](await response.json());
                const list = document.createElement('dl');
                for (const [label, value] of entries) {
                    const term = document.createElement('dt'); term.textContent = label;
                    const detail = document.createElement('dd'); detail.textContent = value == null || value === '' ? '—' : String(value);
                    list.append(term, detail);
                }
                result.replaceChildren(list);
            } catch {
                result.textContent = 'The registry could not be searched.';
            }
        });
    });
})();
