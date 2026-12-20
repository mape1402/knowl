/** Prepares native workflow triggers before the shared Zoorce components bind their events. */
(() => {
    document.querySelectorAll('[data-knowl-create-host]').forEach(host => {
        const button = host.querySelector('button');
        const workflowClasses = host.getAttribute('data-knowl-create-class');
        if (workflowClasses) button.classList.add(...workflowClasses.split(/\s+/).filter(Boolean));
        for (const attribute of [...host.attributes]) if ((attribute.name.startsWith('data-') && attribute.name !== 'data-knowl-create-host') || attribute.name.startsWith('aria-')) {
            button.setAttribute(attribute.name, attribute.value); host.removeAttribute(attribute.name);
        }
    });
})();
