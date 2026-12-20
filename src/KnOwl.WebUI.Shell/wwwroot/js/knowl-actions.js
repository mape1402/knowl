(() => {
    let active;
    const entries = panel => [...panel.querySelectorAll('[role="menuitem"]')].filter(item => !item.disabled && item.getAttribute('aria-disabled') !== 'true');
    const close = restoreFocus => {
        if (!active) return;
        const { root, trigger, panel, placeholder } = active;
        panel.hidden = true; panel.removeAttribute('style'); placeholder.replaceWith(panel);
        root.classList.remove('is-open'); trigger.setAttribute('aria-expanded', 'false'); active = null;
        if (restoreFocus && trigger.isConnected) trigger.focus();
    };
    const open = (root, keyboard = false) => {
        close(false);
        const trigger = root.querySelector('[data-knowl-menu-trigger]'), panel = root.querySelector('[data-knowl-menu-popover]');
        const placeholder = document.createComment('menu anchor');
        panel.replaceWith(placeholder); document.body.append(panel);
        active = { root, trigger, panel, placeholder }; root.classList.add('is-open');
        trigger.setAttribute('aria-expanded', 'true'); panel.hidden = false;
        const anchor = trigger.getBoundingClientRect(), bounds = panel.getBoundingClientRect();
        const left = Math.max(8, Math.min(anchor.right - bounds.width, window.innerWidth - bounds.width - 8));
        const below = anchor.bottom + 5, above = anchor.top - bounds.height - 5;
        panel.style.left = `${left}px`;
        panel.style.top = `${below + bounds.height <= window.innerHeight - 8 ? below : Math.max(8, above)}px`;
        if (keyboard) entries(panel)[0]?.focus();
    };
    // Capture restores the original ancestry before host action handlers or native POST submission run.
    document.addEventListener('click', event => {
        const trigger = event.target.closest('[data-knowl-menu-trigger]');
        if (trigger) { event.preventDefault(); active?.trigger === trigger ? close(false) : open(trigger.closest('[data-knowl-menu]'), event.detail === 0); return; }
        if (active?.panel.contains(event.target) && event.target.closest('[role="menuitem"]')) close(true);
        else if (active && !active.panel.contains(event.target) && !active.root.contains(event.target)) close(false);
    }, true);
    document.addEventListener('keydown', event => {
        const trigger = event.target.closest('[data-knowl-menu-trigger]');
        if (trigger && ['ArrowDown','ArrowUp'].includes(event.key)) {
            event.preventDefault(); open(trigger.closest('[data-knowl-menu]'), true);
            if (event.key === 'ArrowUp') entries(active.panel).at(-1)?.focus(); return;
        }
        if (!active) return;
        if (event.key === 'Escape') { event.preventDefault(); close(true); return; }
        if (event.key === 'Tab') { close(true); return; }
        const items = entries(active.panel), index = items.indexOf(event.target.closest('[role="menuitem"]'));
        if (index < 0) return;
        if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); items[index].click(); }
        else if (['ArrowDown','ArrowUp','Home','End'].includes(event.key)) {
            event.preventDefault();
            items[event.key === 'Home' ? 0 : event.key === 'End' ? items.length - 1 : (index + (event.key === 'ArrowDown' ? 1 : -1) + items.length) % items.length]?.focus();
        }
    });
    document.addEventListener('scroll', event => { if (active && !active.panel.contains(event.target)) close(false); }, true);
    document.addEventListener('knowl:catalog-update', () => close(false));
    window.addEventListener('resize', () => close(false));
})();
