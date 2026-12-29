(() => {
    const blockSize = 25;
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
        return card.getAttribute('data-' + field.replace(/([a-z])([A-Z])/g, '$1-$2').toLowerCase()) || card.dataset[key] || '';
    };
    const cardSelector = '.knowl-catalog-item,.knowl-shared-surface,.knowl-linked-card,.documentation-card,.od-item-card';
    class CatalogActionsRenderer {
        init(params) {
            this.gui = document.createElement('div');
            if (!params.data) return;
            this.card = params.data.card; this.renderers = params.context.actionRenderers;
            for (const renderer of this.renderers) if (renderer.card === this.card) renderer.restore();
            for (const attribute of this.card.attributes) if (attribute.name.startsWith('data-')) this.gui.setAttribute(attribute.name, attribute.value);
            this.gui.removeAttribute('id'); this.gui.removeAttribute('data-open-url'); this.gui.className = 'knowl-grid-actions';
            this.menu = this.card.querySelector('[data-knowl-menu]');
            if (this.menu) {
                this.placeholder = document.createComment('card action anchor');
                this.menu.replaceWith(this.placeholder); this.gui.append(this.menu);
            } else {
                const anchor = this.card.querySelector('.od-item-title a,.documentation-card-title a,a[href]');
                if (!anchor && !this.card.matches('a[href],[data-open-url],[role=button]') && !this.card.querySelector('[data-z-card][role=button]')) return;
                const open = document.createElement(anchor || this.card.matches('a[href]') ? 'a' : 'button');
                if (open.tagName === 'A') open.href = anchor?.href || this.card.href;
                else { open.type = 'button'; open.addEventListener('click', event => { event.stopPropagation(); (this.card.querySelector('[data-z-card][role="button"]') || this.card).click(); }); }
                open.className = 'z-button z-button-ghost knowl-icon-action';
                open.setAttribute('aria-label', 'Open ' + (params.data.values.Name || params.data.values.Version || params.data.identity));
                open.title = open.getAttribute('aria-label'); open.innerHTML = '<i class="bi bi-eye" aria-hidden="true"></i>'; this.gui.append(open);
            }
            this.renderers.add(this);
        }
        getGui() { return this.gui; }
        restore() { if (this.placeholder?.isConnected) this.placeholder.replaceWith(this.menu); }
        destroy() { this.restore(); this.renderers?.delete(this); }
    }
    function mount(root) {
        const cardsHost = root.querySelector('[data-catalog-cards]'), gridHost = root.querySelector('[data-catalog-grid]');
        const search = root.querySelector('[data-catalog-search]'), summary = root.querySelector('[data-catalog-summary]');
        const sentinel = root.querySelector('[data-catalog-sentinel]'), more = root.querySelector('[data-catalog-more]');
        const empty = root.querySelector('[data-catalog-empty]'), loading = root.querySelector('[data-catalog-loading]');
        const columns = JSON.parse(root.querySelector('[data-knowl-catalog-columns]').textContent);
        const server = root.dataset.catalogServerPaged === 'true', size = Number(root.dataset.catalogPageSize || blockSize);
        let total = Number(root.dataset.catalogTotal || 0), generation = 0, cardsLimit = blockSize, pendingLoads = 0, cardsLoading = false, failed = false, api;
        let mode = root.dataset.catalogViewMode || 'grid';
        let gridBootstrapping = !!window.agGrid;
        const versionOrder = root.dataset.catalogVersionOrder === 'true';
        const defaultSortField = root.dataset.catalogSort || columns[0];
        const defaultDescending = versionOrder || root.dataset.catalogDescending === 'true';
        let sortField = defaultSortField, descending = defaultDescending;
        const pages = new Map(), pending = new Map(), controllers = new Set(), actionRenderers = new Set();
        const preference = `knowl-${root.id}-view`;
        const normalize = (card, ordinal) => {
            const values = Object.fromEntries(columns.map(field => [field, fieldValue(card, field)]));
            const identity = card.dataset.catalogId || card.getAttribute('data-open-url') || card.querySelector('a[href]')?.getAttribute('href') || card.id || String(ordinal);
            const name = values.Name || values.Version || fieldValue(card, 'Name') || values.Key || identity;
            const body = card.querySelector('.z-component-card-body') || card;
            const title = card.querySelector('.od-item-title,.documentation-card-title,.runtime-card-top h3,h2,h3') || document.createElement('h2');
            if (!title.textContent.trim()) title.textContent = name;
            title.classList.add('od-item-title'); title.title = title.textContent.trim();
            const menu = card.querySelector('[data-knowl-menu]');
            const badges = [...card.querySelectorAll('.z-badge')];
            const top = document.createElement('div'); top.className = 'od-item-top' + (card.querySelector('.runtime-card-top') ? ' runtime-card-top' : '');
            const icon = document.createElement('i'); icon.className = 'bi bi-' + root.dataset.catalogIcon + ' knowl-card-icon'; icon.setAttribute('aria-hidden', 'true');
            const identityHost = document.createElement('div'); identityHost.className = 'knowl-card-identity'; identityHost.append(title);
            const key = values.Key || (values.Version && values.Name ? 'Version ' + values.Version : fieldValue(card, 'Key'));
            if (key) { const caption = document.createElement('p'); caption.className = 'od-item-meta'; caption.textContent = key; caption.title = key; identityHost.append(caption); }
            top.append(icon, identityHost); if (menu) top.append(menu);
            const band = document.createElement('div'); band.className = 'knowl-card-states' + (card.querySelector('.runtime-card-chip-row') ? ' runtime-card-chip-row' : '');
            badges.forEach(badge => {
                const field = badge.title;
                if (field === 'Decision' || field === 'Application') badge.textContent = field + ': ' + badge.textContent.trim();
                band.append(badge);
            });
            if (!badges.length && values.Status) { const badge = document.createElement('span'); badge.className = 'z-badge'; badge.textContent = values.Status; band.append(badge); }
            for (const field of ['Version', 'Versions', 'Artifacts', 'Targets', 'Environment', 'DistributionMode', 'Language', 'Types', 'Latest', 'Runtime', 'Operation', 'Error', 'Created', 'Updated', 'Requested', 'Deployed']) {
                if (!values[field] || (field === 'Version' && (!values.Name || name.includes(values.Version)))) continue;
                const caption = document.createElement('span'); caption.className = 'knowl-card-fact'; caption.textContent = ['Versions','Artifacts','Targets'].includes(field) ? values[field] + ' ' + (values[field] === '1' ? field.slice(0,-1) : field).toLowerCase() : (['Created','Updated','Requested','Deployed'].includes(field) ? field + ' ' : '') + values[field]; caption.title = caption.textContent; band.append(caption);
            }
            // Move original nodes instead of cloning or discarding native links, forms or listeners.
            const retained = document.createElement('div'); retained.hidden = true; retained.dataset.catalogSource = '';
            retained.append(...body.childNodes); body.replaceChildren(top, band, retained);
            card.dataset.catalogIdentity = identity;
            return { id: identity, identity, ordinal, card, values };
        };
        const initial = [...cardsHost.children].filter(card => card.matches(cardSelector)).map(normalize);
        pages.set(server ? Number(root.dataset.catalogPageNumber || 1) : 1, initial);
        if (!server) total = initial.length;
        const all = () => [...pages.entries()].sort((a,b) => a[0] - b[0]).flatMap(entry => entry[1]);
        const external = [...(root.closest('.knowl-workspace')?.querySelectorAll('.knowl-catalog-search') || [])]
            .find(section => !section.dataset.catalogClaimed && (section.compareDocumentPosition(root) & Node.DOCUMENT_POSITION_FOLLOWING));
        const nativeForm = external?.querySelector('form');
        const query = () => (nativeForm?.querySelector('input[type="search"]') || search).value.trim();
        const emptyMessage = empty.textContent.trim();
        if (nativeForm) {
            external.dataset.catalogClaimed = 'true'; nativeForm.classList.add('knowl-catalog-search-form');
            root.querySelector('[data-catalog-toolbar]').prepend(nativeForm); search.parentElement.hidden = true; external.hidden = true;
        }
        const matches = () => {
            if (server) return all();
            const query = search.value.trim().toLocaleLowerCase();
            const rows = initial.filter(row => !query || Object.values(row.values).some(value => value.toLocaleLowerCase().includes(query)));
            const field = sortField || columns[0];
            return window.KnOwlCatalogOrder.orderRows(rows, field, descending);
        };
        const theme = () => {
            const css = getComputedStyle(document.documentElement), color = token => css.getPropertyValue(token).trim();
            return window.agGrid.themeQuartz.withParams({ accentColor: color('--z-primary'), backgroundColor: color('--z-surface'), foregroundColor: color('--z-text'), borderColor: color('--z-border'), fontSize: 10, spacing: 6 });
        };
        const fitGrid = () => {
            const workspace = root.closest('.knowl-workspace');
            if (!workspace) return;
            if (mode !== 'grid') { workspace.classList.remove('knowl-catalog-constrained'); return; }
            const floating = workspace.querySelector('.knowl-create-floating');
            const gridTop = gridHost.getBoundingClientRect().top;
            if (floating && !workspace.classList.contains('knowl-catalog-constrained') &&
                floating.getBoundingClientRect().top - gridTop - 12 < 80)
                workspace.classList.add('knowl-catalog-constrained');
            const constrained = workspace.classList.contains('knowl-catalog-constrained');
            const bottom = constrained
                ? Math.min(workspace.getBoundingClientRect().bottom, window.innerHeight)
                : floating?.getBoundingClientRect().top || workspace.getBoundingClientRect().bottom;
            const available = bottom - gridHost.getBoundingClientRect().top - (floating && !constrained ? 12 : 1);
            gridHost.style.setProperty('--knowl-grid-height', `${Math.max(80, Math.floor(available - 1))}px`);
        };
        const refitGrid = () => { root.closest('.knowl-workspace')?.classList.remove('knowl-catalog-constrained'); fitGrid(); };
        window.addEventListener('resize', refitGrid);
        root.closest('.knowl-workspace')?.addEventListener('toggle', refitGrid, true);
        if (window.ResizeObserver) {
            const observer = new ResizeObserver(fitGrid);
            observer.observe(root.closest('.knowl-workspace') || root);
        }
        const status = () => {
            const count = server ? all().length : mode === 'grid' ? matches().length : Math.min(cardsLimit, matches().length);
            const countTotal = server ? total : matches().length;
            const isLoading = pendingLoads > 0 || (mode === 'grid' && gridBootstrapping);
            summary.textContent = isLoading ? 'Loading records…' : failed ? 'Unable to load records. Try again.' : countTotal ? `${Math.min(count, countTotal)} loaded of ${countTotal}` : query() ? 'No matching records' : 'No records yet';
            empty.textContent = query() ? emptyMessage : `No ${root.dataset.catalogLabel || 'records'} yet.`;
            empty.hidden = countTotal !== 0 || mode !== 'cards' || !!cardsHost.querySelector('.z-message');
            sentinel.hidden = mode !== 'cards' || cardsLimit >= countTotal;
            more.hidden = mode !== 'cards' || pendingLoads > 0 || (!failed && ('IntersectionObserver' in window || cardsLimit >= countTotal));
            more.textContent = failed ? 'Try again' : 'Load more';
            loading.hidden = !isLoading;
            root.dataset.catalogState = failed ? 'error' : isLoading ? 'loading' : 'ready';
            requestAnimationFrame(fitGrid);
            if (mode === 'cards' && !isLoading && !cardsLoading && !failed && !sentinel.hidden) {
                requestAnimationFrame(() => {
                    const workspace = root.closest('.knowl-workspace');
                    const bounds = workspace?.getBoundingClientRect() || { top: 0, bottom: window.innerHeight };
                    const marker = sentinel.getBoundingClientRect();
                    if (!failed && !sentinel.hidden && marker.top <= bounds.bottom + 200 && marker.bottom >= bounds.top - 200) loadMore();
                });
            }
        };
        const fetchPage = async number => {
            if (pages.has(number)) return pages.get(number);
            if (pending.has(number)) return pending.get(number);
            const current = generation, controller = new AbortController(); controllers.add(controller);
            const request = (async () => {
                const url = new URL(window.location.href);
                [...url.searchParams.keys()].filter(key => ['handler','pagenumber','sort','descending'].includes(key.toLowerCase())).forEach(key => url.searchParams.delete(key));
                url.searchParams.set('handler', 'Items'); url.searchParams.set('pageNumber', String(number));
                url.searchParams.set('sort', sortField || 'Requested'); url.searchParams.set('descending', String(sortField ? descending : true));
                const response = await fetch(url, { signal: controller.signal, headers: { Accept: 'text/html' } });
                const count = response.headers.get('X-KnOwl-Catalog-Total');
                if (!response.ok || count === null) throw new Error('Catalog request failed.');
                const document = new DOMParser().parseFromString(await response.text(), 'text/html');
                if (current !== generation) throw new DOMException('Superseded catalog request', 'AbortError');
                const rows = [...document.body.children].filter(card => card.matches(cardSelector)).map((card,index) => normalize(card,(number-1)*size+index));
                const existing = new Set(all().map(row => row.id));
                if (rows.some(row => existing.has(row.id))) throw new Error('Catalog returned a duplicate identity.');
                rows.forEach(row => { row.card.hidden = true; cardsHost.append(row.card); });
                total = Number(count); pages.set(number, rows); return rows;
            })();
            pending.set(number, request);
            try { return await request; } finally { if (current === generation) pending.delete(number); controllers.delete(controller); }
        };
        const range = async (start, end) => {
            if (!server) return matches().slice(start, end);
            const rows = [];
            for (let number = Math.floor(start / size) + 1; number <= Math.ceil(Math.min(end,total) / size); number++) {
                const page = await fetchPage(number);
                const offset = (number - 1) * size;
                rows.push(...page.filter((_,index) => offset + index >= start && offset + index < end));
            }
            return rows;
        };
        const showCards = async () => {
            if (cardsLoading) return;
            cardsLoading = true; pendingLoads++; failed = false; status(); const current = generation;
            try {
                const rows = await range(0, cardsLimit); if (current !== generation) return;
                const shown = new Set(rows.map(row => row.card));
                all().forEach(row => { row.card.hidden = !shown.has(row.card); });
                rows.forEach(row => cardsHost.append(row.card));
            } catch (error) { if (error.name !== 'AbortError' && current === generation) failed = true; }
            finally { if (current === generation) { pendingLoads--; cardsLoading = false; status(); } }
        };
        const datasource = { getRows: async params => {
            const current = generation; pendingLoads++; failed = false; status();
            try { const rows = await range(params.startRow, params.endRow); if (current !== generation) { params.failCallback(); return; } params.successCallback(rows, server ? total : matches().length); }
            catch (error) { if (current === generation && error.name !== 'AbortError') failed = true; params.failCallback(); }
            finally { if (current === generation) { pendingLoads--; gridBootstrapping = false; status(); } }
        } };
        const reset = () => {
            generation++; controllers.forEach(controller => controller.abort()); controllers.clear(); pending.clear();
            document.dispatchEvent(new CustomEvent('knowl:catalog-update')); actionRenderers.forEach(renderer => renderer.restore());
            if (server) { all().forEach(row => row.card.remove()); pages.clear(); }
            cardsLimit = blockSize; pendingLoads = 0; cardsLoading = false; failed = false; gridBootstrapping = !!api;
            api?.setGridOption('datasource', datasource); if (mode === 'cards') showCards();
        };
        if (window.agGrid) {
            api = window.agGrid.createGrid(gridHost, {
                context: { actionRenderers }, theme: theme(), rowModelType: 'infinite', datasource,
                cacheBlockSize: blockSize, maxBlocksInCache: 20, maxConcurrentDatasourceRequests: 1,
                blockLoadDebounceMillis: 100, rowHeight: 45, headerHeight: 34, suppressMultiSort: true,
                onRowClicked: event => {
                    if (!event.data || event.event?.target?.closest('a,button,input,select,textarea,[data-knowl-menu]')) return;
                    const card = event.data.card;
                    const anchor = card.querySelector('.od-item-title a,.documentation-card-title a');
                    if (anchor) anchor.click();
                    else if (card.matches('a[href],[data-open-url]')) card.click();
                },
                columnDefs: [...columns.map(field => ({ field, headerName: field.replace(/([a-z])([A-Z])/g,'$1 $2'), valueGetter: params => params.data?.values[field], sortable: !versionOrder, resizable: true, flex: 1, minWidth: field === columns[0] ? 180 : 120,
                    cellRenderer: params => {
                        const span = document.createElement('span'); if (!params.data) return span;
                        span.textContent = params.value || '—'; span.title = params.value || '';
                        if (['Status','Decision','Application','Type','Contract'].includes(field)) { const native = [...params.data.card.querySelectorAll('.z-badge')].find(badge => badge.textContent.trim() === params.value); span.className = 'knowl-grid-status ' + (native?.className || 'z-badge'); }
                        return span;
                    } })), { colId:'actions', headerName:'Actions', width:88, minWidth:88, maxWidth:88, sortable:false, cellRenderer:CatalogActionsRenderer }],
                onSortChanged: event => {
                    const selected = event.api.getColumnState().find(column => column.sort);
                    sortField = versionOrder ? 'Version' : selected?.colId || defaultSortField;
                    descending = versionOrder || (selected ? selected.sort === 'desc' : defaultDescending);
                    reset();
                }
            });
        } else { mode = 'cards'; root.querySelector('[data-catalog-view="grid"]').disabled = true; }
        const show = next => {
            document.dispatchEvent(new CustomEvent('knowl:catalog-update'));
            if (next === 'cards') actionRenderers.forEach(renderer => renderer.restore());
            mode = next; root.dataset.catalogViewMode = mode;
            gridHost.hidden = mode !== 'grid'; cardsHost.hidden = mode !== 'cards';
            root.querySelectorAll('[data-catalog-view]').forEach(button => button.setAttribute('aria-pressed',String(button.dataset.catalogView === mode)));
            if (mode === 'cards') showCards(); else { fitGrid(); api?.refreshCells({ force:true }); }
            try { localStorage.setItem(preference,mode); } catch { /* Preferences are optional. */ }
            status();
        };
        root.querySelectorAll('[data-catalog-view]').forEach(button => button.addEventListener('click', () => show(button.dataset.catalogView)));
        search.addEventListener('input',reset);
        const loadMore = () => { if (pendingLoads === 0 && !cardsLoading && mode === 'cards' && (failed || cardsLimit < (server ? total : matches().length))) { if (!failed) cardsLimit += blockSize; showCards(); } };
        more.addEventListener('click',loadMore);
        const observer = 'IntersectionObserver' in window ? new IntersectionObserver(entries => { if (entries.some(entry => entry.isIntersecting)) loadMore(); },{root:root.closest('.knowl-workspace'),rootMargin:'200px'}) : null;
        observer?.observe(sentinel);
        const themeObserver = new MutationObserver(() => { if (api) api.setGridOption('theme',theme()); });
        themeObserver.observe(document.documentElement,{attributes:true,attributeFilter:['data-zoorce-theme']});
        window.addEventListener('pagehide',event => { if (!event.persisted) { observer?.disconnect(); themeObserver.disconnect(); window.removeEventListener('resize', refitGrid); controllers.forEach(controller => controller.abort()); api?.destroy(); } });
        show(mode); root.dataset.catalogReady = 'true';
    }
    const start = () => document.querySelectorAll('[data-knowl-catalog]').forEach(mount);
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded',start,{once:true}); else start();
})();
