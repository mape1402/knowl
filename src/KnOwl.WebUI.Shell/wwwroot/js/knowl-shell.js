(() => {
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
        });
        document.dispatchEvent(new CustomEvent('knowl:theme-change', { detail: { mode } }));
    };
    document.addEventListener('zoorce:theme-change', synchronize);
    document.addEventListener('click', event => {
        if (event.target instanceof Element && event.target.closest('[data-theme-toggle]')) {
            document.querySelector('[data-z-theme-toggle]')?.click();
        }
    });
    synchronize();
})();
