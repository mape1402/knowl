(() => {
    document.querySelectorAll('[data-knowl-create-host]').forEach(host => {
        const button = host.querySelector('button');
        const workflowClasses = host.getAttribute('data-knowl-create-class');
        if (workflowClasses) button.classList.add(...workflowClasses.split(/\s+/).filter(Boolean));
        for (const attribute of [...host.attributes]) if ((attribute.name.startsWith('data-') && attribute.name !== 'data-knowl-create-host') || attribute.name.startsWith('aria-')) {
            button.setAttribute(attribute.name, attribute.value); host.removeAttribute(attribute.name);
        }
    });
    document.addEventListener('click', event => {
        const create = event.target.closest('[data-knowl-create-url]');
        if (create) { const target = new URL(create.dataset.knowlCreateUrl, location.href); if (target.origin === location.origin) location.assign(target.href); }
        const link = event.target.closest('[data-knowl-catalog] a[href]');
        if (link && !link.target && !link.hasAttribute('download')) {
            const target = new URL(link.href, location.href);
            if (target.origin === location.origin) { target.searchParams.set('returnUrl', location.pathname + location.search); link.href = target.href; }
        }
    });
    const root = document.documentElement;
    const synchronize = () => {
        const mode = root.dataset.zoorceTheme === 'dark' ? 'dark' : 'light';
        root.dataset.knowlTheme = mode;
        root.dataset.bsTheme = mode;
        root.style.colorScheme = mode;
        window.ButterMorphHost?.setThemeMode?.(mode);
        document.querySelectorAll('[data-theme-toggle]').forEach(button => {
            button.setAttribute('aria-pressed', String(mode === 'dark'));
            const label = button.querySelector('span');
            if (label) label.textContent = mode === 'dark' ? 'Light' : 'Dark';
            const icon = button.querySelector('i');
            if (icon) icon.className = mode === 'dark' ? 'bi bi-sun' : 'bi bi-moon-stars';
        });
        document.dispatchEvent(new CustomEvent('knowl:theme-change', { detail: { mode } }));
    };
    document.addEventListener('zoorce:theme-change', synchronize);
    document.addEventListener('click', event => {
        if (event.target instanceof Element && event.target.closest('[data-theme-toggle]')) {
            window.Zoorce?.setTheme?.(root.dataset.zoorceTheme === 'dark' ? 'light' : 'dark');
        }
    });
    synchronize();
})();
