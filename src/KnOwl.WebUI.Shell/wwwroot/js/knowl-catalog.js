(() => {
    const pageSize = 25;
    const collator = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' });
    const text = (root, selector) => root.querySelector(selector)?.textContent.trim() || '';
    const fieldValue = (card, field) => {
        const key = field.toLowerCase().replace(/[^a-z0-9]/g, '');
        const explicit = card.getAttribute(`data-catalog-${key}`);
        if (explicit !== null) return explicit;
        const marked = card.querySelector(`[data-catalog-field="${key}"]`);
        if (marked) return marked.textContent.trim();
        if (key === 'name' || key === 'version') return text(card, '.od-item-title,.runtime-card-top h3,.documentation-card-title,h2,h3');
        if (key === 'key') return card.dataset.key || card.dataset.code || text(card, '.od-item-meta,.runtime-card-top p,.documentation-card-key');
        if (key === 'status') return card.dataset.statusLabel || text(card, '.z-badge');
        if (key === 'created' || key === 'updated') return text(card, '.od-card-date,.runtime-card-footer,.od-card-footer,.documentation-card-footer').replace(/^(Created|Updated)\s+/i, '');
        const attribute = field.replace(/([a-z])([A-Z])/g, '$1-$2').toLowerCase();
        return card.getAttribute('data-' + attribute) || card.dataset[key] || '';
    };
    class CatalogActionsRenderer {
        init(params) {
            this.card = params.data.card;
            this.renderers = params.context.actionRenderers;
            for (const renderer of this.renderers) if (renderer.card === this.card) renderer.restore();
            this.gui = document.createElement('div');
            for (const attribute of this.card.attributes) if (attribute.name.startsWith('data-')) this.gui.setAttribute(attribute.name, attribute.value);
            this.gui.removeAttribute('id'); this.gui.removeAttribute('data-open-url');
            this.gui.className = 'knowl-grid-actions';
            this.menu = this.card.querySelector('[data-knowl-menu]');
            if (this.menu) {
                this.placeholder = document.createComment('card action anchor');
                this.menu.replaceWith(this.placeholder); this.gui.append(this.menu);
            } else {
                const anchor = this.card.querySelector('.od-item-title a,.documentation-card-title a,a[href]');
                const open = document.createElement(anchor || this.card.matches('a[href]') ? 'a' : 'button');
                if (open.tagName === 'A') open.href = anchor?.href || this.card.href;
                else { open.type = 'button'; open.addEventListener('click', event => { event.stopPropagation(); (this.card.querySelector('[data-z-card][role=\"button\"]') || this.card).click(); }); }
                open.className = 'z-button z-button-ghost knowl-icon-action';
                open.setAttribute('aria-label', 'Open ' + fieldValue(this.card, 'name'));
                open.title = open.getAttribute('aria-label');
                open.innerHTML = '<i class="bi bi-eye" aria-hidden="true"></i>';
                this.gui.append(open);
            }
            this.renderers.add(this);
        }
        getGui() { return this.gui; }
        restore() { if (this.placeholder?.isConnected) this.placeholder.replaceWith(this.menu); }
        destroy() { this.restore(); this.renderers.delete(this); }
    }
    const workspaceHeading = root => [...(root.closest('.knowl-workspace')?.querySelectorAll('.knowl-catalog-header,.release-page-head') || [])]
        .find(heading => !!(heading.compareDocumentPosition(root) & Node.DOCUMENT_POSITION_FOLLOWING));
    function mount(root) {
        const serverPaged = root.dataset.catalogServerPaged === 'true';
        const serverPage = Number(root.dataset.catalogPageNumber || 1);
        const serverSize = Number(root.dataset.catalogPageSize || pageSize);
        const total = Number(root.dataset.catalogTotal || 0);
        const navigateSort = (field, desc) => {
            const nextField = field || 'Requested', nextDesc = field ? desc : true;
            if (nextField === root.dataset.catalogSort && nextDesc === (root.dataset.catalogDescending === 'true')) return;
            const url = new URL(window.location.href);
            // Model binding is case-insensitive; remove old spellings to prevent duplicate query values.
            [...url.searchParams.keys()].filter(key => ['sort','descending','pagenumber'].includes(key.toLowerCase())).forEach(key => url.searchParams.delete(key));
            url.searchParams.set('sort', nextField); url.searchParams.set('descending', String(nextDesc)); url.searchParams.set('pageNumber', '1');
            window.location.assign(url.href);
        };
        const cardsHost = root.querySelector('[data-catalog-cards]');
        const gridHost = root.querySelector('[data-catalog-grid]');
        const search = root.querySelector('[data-catalog-search]');
        const summary = root.querySelector('[data-catalog-summary]');
        const pager = root.querySelector('[data-catalog-pagination]');
        const cards = [...cardsHost.children].filter(card => card.matches('.knowl-catalog-item,.knowl-shared-surface,.knowl-linked-card,.documentation-card,.od-item-card'));
        cards.forEach(card => {
            const body = card.querySelector('.z-component-card-body') || card;
            const top = body.querySelector('.od-item-top,.runtime-card-top,.documentation-card-top,.release-card-head');
            if (!top) return;
            top.classList.add('od-item-top');
            const title = top.querySelector('h2,h3');
            if (title) title.classList.add('od-item-title');
            if (title) title.title = title.textContent.trim();
            top.querySelectorAll('.od-item-meta,.documentation-card-key').forEach(element => element.title = element.textContent.trim());
            if (title && !top.querySelector('.knowl-card-icon')) {
                const icon = document.createElement('i'); icon.className = 'bi bi-' + root.dataset.catalogIcon + ' knowl-card-icon'; icon.setAttribute('aria-hidden','true'); top.prepend(icon);
            }
            const menu = top.querySelector('[data-knowl-menu]'); if (menu) top.append(menu);
            top.querySelectorAll('.z-badge').forEach(badge => {
                const band = body.querySelector('.runtime-card-chip-row');
                if (!band) { body.append(badge); return; }
                const readiness = band.lastElementChild;
                if (readiness?.textContent.trim() === badge.textContent.trim()) readiness.remove();
                else if (readiness) { readiness.title = 'Configuration readiness'; readiness.textContent = 'Setup: ' + readiness.textContent.trim(); }
                band.append(badge);
            });
            [...top.children].filter(child => child.tagName === 'DIV' && !child.children.length && !child.textContent.trim()).forEach(child => child.remove());
        });
        if (root.id.includes('-index-')) {
            const heading = workspaceHeading(root);
            const create = heading?.querySelector(':scope > button.z-button-primary,:scope > .event-list-actions > button.z-button-primary');
            if (heading && !heading.querySelector(':scope > a,:scope > .event-list-actions > a')) {
                heading.classList.add('knowl-catalog-heading'); heading.querySelector(':scope > div')?.classList.add('z-visually-hidden');
            }
            if (create) {
                heading.classList.add('knowl-catalog-heading');
                heading.querySelector(':scope > div')?.classList.add('z-visually-hidden');
                const label = create.textContent.trim(); create.setAttribute('aria-label',label); create.title = label;
                create.classList.add('z-fab','knowl-create-action');
                const icon = document.createElement('span'); icon.setAttribute('aria-hidden','true'); icon.textContent = '+';
                const caption = document.createElement('span'); caption.className = 'z-visually-hidden'; caption.textContent = label;
                create.replaceChildren(icon,caption);
            }
        }
        const columns = JSON.parse(root.querySelector('[data-knowl-catalog-columns]').textContent);
        const rows = cards.map((card, index) => ({ id: String(index), card, values: Object.fromEntries(columns.map(field => [field, fieldValue(card, field)])) }));
        let page = 0, sortField = '', descending = false, mode = 'grid', rendering = false, api;
        if (serverPaged) { sortField = root.dataset.catalogSort; descending = root.dataset.catalogDescending === 'true'; }
        const actionRenderers = new Set();
        const preference = `knowl-${root.id}-view`;
        try { if (localStorage.getItem(preference) === 'cards') mode = 'cards'; } catch { /* Storage is optional. */ }
        // Native GET search remains authoritative across the full server dataset.
        // Keep it compact and in the same toolbar for either presentation.
        const workspace = root.closest('.knowl-workspace');
        const candidates = workspace ? [...workspace.querySelectorAll('.knowl-catalog-search')] : [];
        const external = candidates.find(section => !section.dataset.catalogClaimed && !!(section.compareDocumentPosition(root) & Node.DOCUMENT_POSITION_FOLLOWING));
        if (external) {
            const form = external.querySelector('form');
            if (form) {
                external.dataset.catalogClaimed = 'true';
                form.classList.add('knowl-catalog-search-form');
                root.querySelector('[data-catalog-toolbar]').prepend(form);
                search.parentElement.hidden = true;
                external.hidden = true;
            }
        }
        const sort = document.createElement('select');
        sort.className = 'z-form-input z-form-select knowl-catalog-sort';
        sort.setAttribute('aria-label', `Sort ${root.dataset.catalogLabel}`);
        sort.append(new Option('Default order', ''));
        columns.forEach(field => { sort.append(new Option(`${field.replace(/([a-z])([A-Z])/g,'$1 $2')}: ascending`, field), new Option(`${field.replace(/([a-z])([A-Z])/g,'$1 $2')}: descending`, `${field}:desc`)); });
        root.querySelector('[data-catalog-toolbar]').insertBefore(sort, summary);
        sort.value = sortField + (descending ? ':desc' : '');
        const theme = () => {
            const css = getComputedStyle(document.documentElement);
            const color = token => css.getPropertyValue(token).trim();
            return window.agGrid.themeQuartz.withParams({ accentColor: color('--z-primary'), backgroundColor: color('--z-surface'), foregroundColor: color('--z-text'), borderColor: color('--z-border'), fontSize: 10, spacing: 6 });
        };
        const filtered = () => {
            if (serverPaged) return rows;
            const query = search.value.trim().toLocaleLowerCase();
            const result = rows.filter(row => !query || Object.values(row.values).some(value => value.toLocaleLowerCase().includes(query)));
            if (sortField) result.sort((a, b) => (descending ? -1 : 1) * collator.compare(a.values[sortField], b.values[sortField]) || Number(a.id) - Number(b.id));
            return result;
        };
        const render = () => {
            const matches = filtered();
            page = Math.max(0, Math.min(page, Math.ceil(matches.length / pageSize) - 1));
            const visible = serverPaged ? matches : matches.slice(page * pageSize, (page + 1) * pageSize);
            const showing = new Set(visible.map(row => row.card));
            cards.forEach(card => { card.hidden = !showing.has(card); });
            // Reorder the original nodes: native event handlers and form identity survive.
            matches.forEach(row => cardsHost.append(row.card));
            summary.textContent = matches.length ? `Showing ${page * pageSize + 1}–${Math.min((page + 1) * pageSize, matches.length)} of ${matches.length}` : 'No matching records';
            if (serverPaged) summary.textContent = total ? `Showing ${(serverPage - 1) * serverSize + 1}–${(serverPage - 1) * serverSize + matches.length} of ${total}` : 'No matching records';
            pager.hidden = serverPaged || matches.length <= pageSize;
            const empty = root.querySelector('[data-catalog-empty]');
            if (empty) empty.hidden = matches.length !== 0 || mode !== 'cards' || !!cardsHost.querySelector('.z-message');
            root.querySelector('[data-catalog-page]').textContent = `${page + 1} / ${Math.max(1, Math.ceil(matches.length / pageSize))}`;
            root.querySelector('[data-catalog-previous]').disabled = page === 0;
            root.querySelector('[data-catalog-next]').disabled = (page + 1) * pageSize >= matches.length;
            document.dispatchEvent(new CustomEvent('knowl:catalog-update'));
            if (api) { rendering = true; api.setGridOption('rowData', visible); rendering = false; }
        };
        if (window.agGrid) {
            api = window.agGrid.createGrid(gridHost, {
                context: { actionRenderers }, theme: theme(), rowHeight: 45, headerHeight: 34, rowData: [], suppressMultiSort: true,
                getRowId: params => params.data.id,
                columnDefs: [...columns.map(field => ({ field, headerName: field.replace(/([a-z])([A-Z])/g, '$1 $2'), valueGetter: params => params.data?.values[field], sortable: true, resizable: true, flex: 1, minWidth: field === 'Name' ? 180 : 120,
                    sort: serverPaged && field === sortField ? (descending ? 'desc' : 'asc') : undefined,
                    comparator: serverPaged ? () => 0 : undefined,
                    cellRenderer: params => {
                        const span = document.createElement('span'); span.textContent = params.value || '—'; span.title = params.value || '';
                        if (['Status','Decision','Application','Type','Contract'].includes(field)) {
                            const badge = [...params.data.card.querySelectorAll('.z-badge')].find(element => element.textContent.trim() === String(params.value));
                            span.className = `knowl-grid-status ${badge?.className || 'z-badge'}`;
                        }
                        return span;
                    } })), { colId: 'actions', headerName: 'Actions', width: 88, minWidth: 88, maxWidth: 88, sortable: false, cellRenderer: CatalogActionsRenderer }],
                onSortChanged: event => {
                    if (rendering) return;
                    const column = event.api.getColumnState().find(column => column.sort);
                    if (serverPaged) { navigateSort(column?.colId || '', column?.sort === 'desc'); return; }
                    sortField = column?.colId || ''; descending = column?.sort === 'desc'; sort.value = sortField + (descending ? ':desc' : ''); page = 0; render();
                }
            });
        } else { mode = 'cards'; root.querySelector('[data-catalog-view="grid"]').disabled = true; }
        const show = next => {
            document.dispatchEvent(new CustomEvent('knowl:catalog-update'));
            if (next === 'cards') for (const renderer of actionRenderers) renderer.restore();
            mode = next; gridHost.hidden = mode !== 'grid'; cardsHost.hidden = mode !== 'cards';
            root.querySelectorAll('[data-catalog-view]').forEach(button => button.setAttribute('aria-pressed', String(button.dataset.catalogView === mode)));
            if (mode === 'grid') api?.refreshCells({ force: true });
            const empty = root.querySelector('[data-catalog-empty]'); if (empty) empty.hidden = filtered().length !== 0 || mode !== 'cards' || !!cardsHost.querySelector('.z-message');
            try { localStorage.setItem(preference, mode); } catch { /* Storage is optional. */ }
        };
        root.querySelectorAll('[data-catalog-view]').forEach(button => button.addEventListener('click', () => show(button.dataset.catalogView)));
        search.addEventListener('input', () => { page = 0; render(); });
        sort.addEventListener('change', () => {
            if (serverPaged) { navigateSort(sort.value.split(':')[0], sort.value.endsWith(':desc')); return; }
            [sortField] = sort.value.split(':'); descending = sort.value.endsWith(':desc'); page = 0;
            if (api) { rendering = true; api.applyColumnState({ defaultState: { sort: null }, state: sortField ? [{ colId: sortField, sort: descending ? 'desc' : 'asc' }] : [] }); rendering = false; }
            render();
        });
        root.querySelector('[data-catalog-previous]').addEventListener('click', () => { page--; render(); });
        root.querySelector('[data-catalog-next]').addEventListener('click', () => { page++; render(); });
        const observer = new MutationObserver(() => { if (api) api.setGridOption('theme', theme()); });
        observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-zoorce-theme'] });
        window.addEventListener('pagehide', event => { if (!event.persisted) { observer.disconnect(); api?.destroy(); } });
        render(); show(mode);
        root.dataset.catalogReady = 'true';
    }
    const start = () => document.querySelectorAll('[data-knowl-catalog]').forEach(mount);
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start, { once: true }); else start();
})();
