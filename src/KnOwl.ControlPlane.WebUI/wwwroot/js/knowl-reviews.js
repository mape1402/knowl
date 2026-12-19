(() => {
    const workspace = document.querySelector('.knowl-review-workspace,.knowl-version-workspace');
    if (!workspace) return;
    const tabs = [...workspace.querySelectorAll('[data-review-schema-tab]')];
    const frames = [...workspace.querySelectorAll('[data-review-schema-frame]')];
    const theme = () => document.documentElement.dataset.knowlTheme || document.documentElement.dataset.zoorceTheme || 'light';
    const sync = frame => { if (frame.src && frame.contentWindow) window.ButterMorphHost?.notifyThemeMode?.(frame.contentWindow, theme()); };
    const select = tab => {
        tabs.forEach(item => { const active = item === tab; item.setAttribute('aria-selected', String(active)); item.tabIndex = active ? 0 : -1; });
        workspace.querySelectorAll('[data-review-schema-panel]').forEach(panel => {
            panel.hidden = panel.dataset.reviewSchemaPanel !== tab.dataset.reviewSchemaTab;
            const frame = panel.querySelector('iframe');
            if (!panel.hidden && !frame.getAttribute('src')) {
                const url = new URL(frame.dataset.reviewSchemaUrl, window.location.href);
                url.searchParams.set('themeMode', theme());
                frame.src = url.href;
            }
        });
    };
    frames.forEach(frame => frame.addEventListener('load', () => { sync(frame); frame.previousElementSibling.hidden = true; }));
    tabs.forEach((tab,index) => {
        tab.addEventListener('click', () => select(tab));
        tab.addEventListener('keydown', event => {
            const next = event.key === 'ArrowRight' ? tabs[(index+1)%tabs.length] : event.key === 'ArrowLeft' ? tabs[(index+tabs.length-1)%tabs.length] : event.key === 'Home' ? tabs[0] : event.key === 'End' ? tabs[tabs.length-1] : null;
            if (next) { event.preventDefault(); select(next); next.focus(); }
        });
    });
    document.addEventListener('knowl:theme-change', () => frames.forEach(sync));
    document.querySelectorAll('[data-review-dialog]').forEach(button => button.addEventListener('click', () => document.getElementById(button.dataset.reviewDialog)?.open?.(button)));
    document.querySelectorAll('[data-review-copy-link]').forEach(button => button.addEventListener('click', async () => {
        try { await navigator.clipboard.writeText(window.location.href); button.querySelector('span').textContent = 'Copied'; }
        catch { button.querySelector('span').textContent = 'Copy the browser address'; }
    }));
    if (tabs.length) select(tabs[0]);
})();
