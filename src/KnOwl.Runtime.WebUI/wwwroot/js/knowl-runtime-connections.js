// Coordinates native Runtime connection handlers with the shared wizard and dialogs.
(() => {
    const modalElement = document.getElementById('controlPlaneWizardModal');
    if (!modalElement || typeof modalElement.open !== 'function') return;

    const modal = modalElement;
    const generatedModal = document.getElementById('runtimeGeneratedCredentialsModal');
    const importModal = document.getElementById('controlPlaneImportCredentialsModal');
    const importError = document.getElementById('runtime-credential-import-error');
    const pendingActions = new WeakSet();
    const bindAction = (element, type, action) => {
        element.addEventListener(type, async event => {
            if (pendingActions.has(element)) { event.preventDefault(); return; }
            pendingActions.add(element);
            const wasDisabled = element.disabled;
            if ('disabled' in element) element.disabled = true;
            element.setAttribute('aria-busy', 'true');
            try { await action(event); }
            finally {
                pendingActions.delete(element);
                if ('disabled' in element) element.disabled = wasDisabled;
                element.removeAttribute('aria-busy');
            }
        });
    };
    generatedModal.addEventListener('zoorce:dialog:close', () => {
        document.getElementById('runtimeGeneratedJson').value = '';
        document.getElementById('runtimeGeneratedBase64').value = '';
    });
    const baseSteps = {
        Push: ['basic', 'policy', 'runtimeCredentials'],
        Pull: ['basic', 'policy', 'controlPlaneCredentials'],
        Hybrid: ['basic', 'policy', 'runtimeCredentials', 'controlPlaneCredentials']
    };
    let steps = [...baseSteps.Hybrid];
    let activeStep = 'basic';
    let current = null;
    let changedDuringSession = false;
    modal.addEventListener('zoorce:dialog:close', () => {
        if (!changedDuringSession) return;
        changedDuringSession = false;
        window.location.reload();
    });

    const wizardElement = document.getElementById('runtime-connection-wizard');
    const wizard = window.ZoorceWizards?.get(wizardElement);
    if (!wizard) return;
    const allSteps = ['basic', 'policy', 'runtimeCredentials', 'controlPlaneCredentials', 'verify'];
    const completedSteps = new Set();
    let transitioning = false;
    const backButton = wizardElement.querySelector('[data-z-wizard-previous]');
    const nextButton = wizardElement.querySelector('[data-z-wizard-next]');
    backButton.id = 'controlPlaneWizardBack';
    nextButton.id = 'controlPlaneWizardNext';

    const showToast = (message, type = 'info') => {
        const notify = type === 'error' ? window.Zoorce?.danger : type === 'success' ? window.Zoorce?.success : window.Zoorce?.info;
        notify?.(type === 'error' ? 'Review' : 'Message', message);
    };

    const value = key => current?.[key] ?? '';
    const isPushMode = mode => mode === 'Push' || mode === 'Hybrid';
    const isPullMode = mode => mode === 'Pull' || mode === 'Hybrid';
    const isActiveCredential = status => status === 'Active';
    const canCheckConnection = () => value('isEnabled') === true && value('status') === 'Enabled' && isPullMode(value('distributionMode') || 'Hybrid');
    const isConfigured = () => {
        const mode = value('distributionMode') || 'Hybrid';
        return (!isPushMode(mode) || isActiveCredential(value('inboundCredentialStatus'))) &&
            (!isPullMode(mode) || (isActiveCredential(value('outboundCredentialStatus')) &&
                !!String(value('endpointBaseUri') || '').trim() &&
                !!String(value('remoteRuntimeNodeId') || '').trim()));
    };
    const pick = (source, ...names) => {
        for (const name of names) {
            const next = source?.[name];
            if (next !== undefined && next !== null) return next;
        }
        return '';
    };

    const readBasicState = () => ({
        id: value('id'),
        name: document.getElementById('controlPlaneNameInput')?.value || '',
        key: document.getElementById('controlPlaneKeyInput')?.value || '',
        description: document.getElementById('controlPlaneDescriptionInput')?.value || '',
        distributionMode: value('distributionMode') || 'Hybrid',
        distributionModeLabel: value('distributionModeLabel') || 'Both directions',
        endpointBaseUri: value('endpointBaseUri'),
        remoteRuntimeNodeId: value('remoteRuntimeNodeId'),
        status: value('status') || 'Pending',
        statusLabel: value('statusLabel') || 'Pending',
        isEnabled: value('isEnabled') === true,
        inboundCredentialStatus: value('inboundCredentialStatus') || 'Missing',
        outboundCredentialStatus: value('outboundCredentialStatus') || 'Missing'
    });

    const readNodeFromCard = element => {
        const card = element?.closest('[data-control-plane-card]');
        if (!card) return null;
        return {
            id: card.dataset.id || '',
            key: card.dataset.key || '',
            name: card.dataset.name || '',
            distributionMode: card.dataset.distributionMode || 'Hybrid',
            distributionModeLabel: card.dataset.distributionModeLabel || 'Both directions',
            endpointBaseUri: card.dataset.endpointBaseUri || '',
            remoteRuntimeNodeId: card.dataset.remoteRuntimeNodeId || '',
            status: card.dataset.status || 'Pending',
            statusLabel: card.dataset.statusLabel || 'Pending',
            isEnabled: card.dataset.enabled === 'true',
            description: card.dataset.description || '',
            inboundCredentialStatus: card.dataset.inboundCredentialStatus || 'Missing',
            outboundCredentialStatus: card.dataset.outboundCredentialStatus || 'Missing',
            inboundClientId: card.dataset.inboundClientId || '',
            inboundKeyId: card.dataset.inboundKeyId || '',
            inboundAllowedScopes: card.dataset.inboundAllowedScopes || '',
            inboundCredentialCreatedAt: card.dataset.inboundCredentialCreatedAt || '-',
            outboundClientId: card.dataset.outboundClientId || '',
            outboundKeyId: card.dataset.outboundKeyId || '',
            outboundRequestedScopes: card.dataset.outboundRequestedScopes || '',
            outboundCredentialImportedAt: card.dataset.outboundCredentialImportedAt || '-',
            createdAt: card.dataset.createdAt || '-',
            updatedAt: card.dataset.updatedAt || '-',
            isConfigured: card.dataset.configured === 'true',
            canCheckConnection: card.dataset.canCheckConnection === 'true'
        };
    };

    const setField = (name, nextValue) => {
        document.querySelectorAll(`[data-control-plane-field="${name}"]`).forEach(input => {
            if (input.type === 'radio') {
                input.checked = input.value === String(nextValue || '');
            } else {
                input.value = nextValue ?? '';
            }
        });
    };

    const setText = (id, nextValue) => {
        const element = document.getElementById(id);
        if (element) element.textContent = nextValue || '-';
    };

    const syncForms = () => {
        setField('id', value('id'));
        setField('key', value('key'));
        setField('name', value('name'));
        setField('distributionMode', value('distributionMode') || 'Hybrid');
        setField('endpointBaseUri', value('endpointBaseUri'));
        setField('remoteRuntimeNodeId', value('remoteRuntimeNodeId'));
        setField('isEnabled', value('isEnabled') === true ? 'true' : 'false');
        setField('description', value('description'));

        modalElement.querySelectorAll('input[name="Input.DistributionMode"]').forEach(input => {
            input.checked = input.value === (value('distributionMode') || 'Hybrid');
        });

        setText('runtimeCredentialStatus', value('inboundCredentialStatus') || 'Missing');
        setText('controlPlaneCredentialStatus', value('outboundCredentialStatus') || 'Missing');
        setText('runtimeInboundClientId', value('inboundClientId'));
        setText('runtimeInboundKeyId', value('inboundKeyId'));
        setText('runtimeInboundScopes', value('inboundAllowedScopes'));
        setText('runtimeInboundCreatedAt', value('inboundCredentialCreatedAt'));
        setText('controlPlaneEndpointSummary', value('endpointBaseUri'));
        setText('remoteRuntimeNodeSummary', value('remoteRuntimeNodeId'));
        setText('controlPlaneOutboundClientId', value('outboundClientId'));
        setText('controlPlaneOutboundKeyId', value('outboundKeyId'));
        setText('controlPlaneOutboundScopes', value('outboundRequestedScopes'));
        setText('controlPlaneOutboundImportedAt', value('outboundCredentialImportedAt'));
        setText('controlPlaneVerifyMode', value('distributionModeLabel') || value('distributionMode'));
        setText('controlPlaneVerifyEndpoint', value('endpointBaseUri'));
        setText('controlPlaneVerifyRemoteNode', value('remoteRuntimeNodeId'));
        setText('controlPlaneVerifyReadiness', isConfigured() ? 'Ready' : 'Pending credentials');

        const mode = value('distributionMode') || 'Hybrid';
        steps = [...(baseSteps[mode] || baseSteps.Hybrid)];
        if (canCheckConnection()) {
            steps.push('verify');
        }

        wizard.applySnapshot({ steps: allSteps.map(id => ({
            id, isVisible: steps.includes(id), isNavigable: steps.includes(id),
            state: id === activeStep ? 'Active' : completedSteps.has(id) ? 'Completed' : 'Pending'
        })) });
    };

    const setStep = (step, reset = false) => {
        syncForms();
        if (!steps.includes(step)) step = steps[0] || 'basic';
        if (reset) wizard.applySnapshot({ currentStepId: step, steps: [] });
        else if (wizard.currentStepId() !== step && !wizard.commit(step, steps.indexOf(step) < steps.indexOf(activeStep) ? 'previous' : 'next')) return;
        activeStep = step;
        syncForms();
    };

    const applyNode = node => {
        if (!node) {
            syncForms();
            return;
        }

        current = {
            ...current,
            id: pick(node, 'id', 'Id') || value('id'),
            key: pick(node, 'key', 'Key'),
            name: pick(node, 'name', 'Name'),
            distributionModeLabel: pick(node, 'distributionModeLabel', 'DistributionModeLabel') || pick(node, 'distributionMode', 'DistributionMode'),
            distributionMode: pick(node, 'distributionMode', 'DistributionMode') || 'Hybrid',
            endpointBaseUri: pick(node, 'endpointBaseUri', 'EndpointBaseUri'),
            remoteRuntimeNodeId: pick(node, 'remoteRuntimeNodeId', 'RemoteRuntimeNodeId'),
            status: pick(node, 'status', 'Status') || 'Pending',
            statusLabel: pick(node, 'statusLabel', 'StatusLabel') || pick(node, 'status', 'Status'),
            isEnabled: pick(node, 'isEnabled', 'IsEnabled') === true || pick(node, 'isEnabled', 'IsEnabled') === 'true',
            description: pick(node, 'description', 'Description'),
            inboundCredentialStatus: pick(node, 'inboundCredentialStatus', 'InboundCredentialStatus') || 'Missing',
            outboundCredentialStatus: pick(node, 'outboundCredentialStatus', 'OutboundCredentialStatus') || 'Missing',
            inboundClientId: pick(node, 'inboundClientId', 'InboundClientId'),
            inboundKeyId: pick(node, 'inboundKeyId', 'InboundKeyId'),
            inboundAllowedScopes: pick(node, 'inboundAllowedScopes', 'InboundAllowedScopes'),
            inboundCredentialCreatedAt: pick(node, 'inboundCredentialCreatedAt', 'InboundCredentialCreatedAt'),
            outboundClientId: pick(node, 'outboundClientId', 'OutboundClientId'),
            outboundKeyId: pick(node, 'outboundKeyId', 'OutboundKeyId'),
            outboundRequestedScopes: pick(node, 'outboundRequestedScopes', 'OutboundRequestedScopes'),
            outboundCredentialImportedAt: pick(node, 'outboundCredentialImportedAt', 'OutboundCredentialImportedAt'),
            createdAt: pick(node, 'createdAt', 'CreatedAt'),
            updatedAt: pick(node, 'updatedAt', 'UpdatedAt')
        };
        syncForms();
    };

    const readDesignNodeId = payload =>
        payload?.designNodeId ||
        payload?.DesignNodeId ||
        payload?.node?.id ||
        payload?.node?.Id ||
        payload?.Node?.id ||
        payload?.Node?.Id ||
        '';

    const ensureDesignNodeId = payload => {
        const designNodeId = readDesignNodeId(payload);
        if (designNodeId) {
            current = { ...current, id: designNodeId };
            syncForms();
        }
    };

    const applyPayloadNode = payload => {
        changedDuringSession = true;
        ensureDesignNodeId(payload);
        applyNode(payload.node || payload.Node || current);
        ensureDesignNodeId(payload);
    };

    const postForm = async form => {
        const response = await fetch(form.action, {
            method: 'POST',
            body: new FormData(form),
            headers: { 'X-Requested-With': 'XMLHttpRequest' }
        });
        const text = await response.text();
        let payload = {};
        if (text) {
            try { payload = JSON.parse(text); } catch { payload = { message: text }; }
        }
        if (!response.ok) {
            throw new Error(payload.message || 'The operation failed.');
        }
        return payload;
    };

    const saveBasic = async () => {
        current = { ...current, ...readBasicState() };
        syncForms();
        const payload = await postForm(document.getElementById('controlPlaneBasicForm'));
        applyPayloadNode(payload);
        completedSteps.add('basic');
        showToast(payload.message || 'Control Plane connection saved.');
    };

    const savePolicy = async () => {
        current = {
            ...current,
            distributionMode: modalElement.querySelector('input[name="Input.DistributionMode"]:checked')?.value || 'Hybrid'
        };
        syncForms();
        const payload = await postForm(document.getElementById('controlPlanePolicyForm'));
        applyPayloadNode(payload);
        completedSteps.add('policy');
        showToast(payload.message || 'Distribution policy saved.');
    };

    const moveNextOrComplete = async () => {
        completedSteps.add(activeStep);
        const index = steps.indexOf(activeStep);
        const next = steps[index + 1];
        if (next) {
            setStep(next);
            return;
        }

        modal.close();
    };

    const openWizard = trigger => {
        const compactMenu = trigger?.closest?.('[data-knowl-menu]');
        const menu = compactMenu || trigger?.closest?.('[data-z-dropdown-menu]');
        const menuTrigger = menu?.querySelector(compactMenu ? '[data-knowl-menu-trigger]' : '[data-z-menu-trigger]');
        const card = trigger?.closest?.('[data-control-plane-card]');
        const opener = menuTrigger || (trigger?.matches?.('button') ? trigger : card?.querySelector('.runtime-connection-title')) || trigger;
        const popover = menu?.querySelector(compactMenu ? '[data-knowl-menu-popover]' : '[data-z-menu-popover]');
        if (menuTrigger && popover && !popover.hidden) menuTrigger.click();
        current = readNodeFromCard(trigger) || {
            id: '',
            key: '',
            name: '',
            distributionMode: 'Hybrid',
            distributionModeLabel: 'Both directions',
            endpointBaseUri: '',
            remoteRuntimeNodeId: '',
            status: 'Pending',
            statusLabel: 'Pending',
            isEnabled: false,
            description: '',
            inboundCredentialStatus: 'Missing',
            outboundCredentialStatus: 'Missing'
        };
        document.getElementById('controlPlaneWizardModalLabel').textContent = current.id ? current.name : 'Create Control Plane connection';
        document.getElementById('controlPlaneWizardSubtitle').textContent = current.id ? `${current.key || '-'} - ${current.distributionModeLabel || '-'}` : 'Create the connection, choose policy, exchange credentials, then verify.';
        document.getElementById('controlPlaneCredentialsJson').value = '';
        changedDuringSession = false;
        completedSteps.clear();
        setStep('basic', true);
        modal.open(opener);
    };

    document.querySelectorAll('.js-open-control-plane-wizard').forEach(button => {
        button.addEventListener('click', event => {
            event.stopPropagation();
            openWizard(button);
        });
    });

    document.querySelectorAll('[data-control-plane-card]').forEach(card => {
        card.addEventListener('click', event => {
            if (event.target.closest('a, button, input, select, textarea, form, .runtime-card-menu')) return;
            openWizard(card);
        });
    });

    modalElement.querySelectorAll('input[name="Input.DistributionMode"]').forEach(input => {
        input.addEventListener('change', event => {
            current = { ...current, distributionMode: event.target.value };
            syncForms();
        });
    });

    const advance = async () => {
        try {
            if (activeStep === 'basic') {
                if (!document.getElementById('controlPlaneBasicForm').reportValidity()) return;
                await saveBasic();
                setStep('policy');
                return;
            }
            if (activeStep === 'policy') {
                await savePolicy();
                await moveNextOrComplete();
                return;
            }
            if (activeStep === 'runtimeCredentials') {
                if (isPushMode(value('distributionMode')) && !isActiveCredential(value('inboundCredentialStatus'))) {
                    throw new Error('Generate Runtime credentials before continuing.');
                }
                await moveNextOrComplete();
                return;
            }
            if (activeStep === 'controlPlaneCredentials') {
                if (isPullMode(value('distributionMode')) && !isConfigured()) {
                    throw new Error('Import Control Plane credentials before continuing.');
                }
                await moveNextOrComplete();
                return;
            }
            if (activeStep === 'verify') {
                await moveNextOrComplete();
            }
        } catch (error) {
            showToast(error.message || 'Review the Control Plane setup.', 'error');
        }
    };

    wizardElement.addEventListener('zoorce:wizard:request-action', async event => {
        event.preventDefault();
        if (transitioning) return;
        if (event.detail.action === 'cancel') { modal.close(); return; }
        if (event.detail.isBackward) { setStep(event.detail.targetStepId); return; }
        transitioning = true;
        wizardElement.setAttribute('aria-busy', 'true');
        nextButton.disabled = true;
        backButton.disabled = true;
        try { await advance(); }
        finally {
            transitioning = false;
            wizardElement.removeAttribute('aria-busy');
            wizard.applySnapshot({ steps: [] });
        }
    });

    bindAction(document.getElementById('controlPlaneGenerateCredentialsButton'), 'click', async () => {
        try {
            if (!value('id')) {
                throw new Error('Save basic data before generating Runtime credentials.');
            }

            const payload = await postForm(document.getElementById('controlPlaneGenerateCredentialForm'));
            applyPayloadNode(payload);
            document.getElementById('runtimeGeneratedJson').value = payload.credentialsJson || '';
            document.getElementById('runtimeGeneratedBase64').value = payload.credentialsBase64 || '';
            document.getElementById('runtimeGeneratedCredentialNodeName').textContent = value('name') || 'Control Plane';
            generatedModal.open(document.getElementById('controlPlaneGenerateCredentialsButton'));
            showToast(payload.message || 'Runtime credentials generated.');
        } catch (error) {
            showToast(error.message || 'Credential generation failed.', 'error');
        }
    });

    document.getElementById('controlPlaneOpenImportCredentialsButton').addEventListener('click', () => {
        if (!value('id')) {
            showToast('Save basic data before importing Control Plane credentials.', 'error');
            return;
        }

        document.getElementById('controlPlaneCredentialsJson').value = '';
        importError.hidden = true;
        importError.textContent = '';
        importModal.open(document.getElementById('controlPlaneOpenImportCredentialsButton'));
    });

    bindAction(document.getElementById('controlPlaneImportCredentialForm'), 'submit', async event => {
        event.preventDefault();
        event.stopPropagation();
        if (!event.currentTarget.reportValidity()) return;
        importError.hidden = true;
        try {
            const payload = await postForm(event.currentTarget);
            applyPayloadNode(payload);
            importModal.close();
            showToast(payload.message || 'Control Plane credentials imported.');
        } catch (error) {
            importError.textContent = error.message || 'Credential import failed.';
            importError.hidden = false;
            showToast(error.message || 'Credential import failed.', 'error');
        }
    });

    bindAction(document.getElementById('controlPlaneValidateButton'), 'click', async () => {
        try {
            const payload = await postForm(document.getElementById('controlPlaneValidateForm'));
            applyPayloadNode(payload);
            showToast(payload.message || 'Connection checked.', payload.succeeded ? 'success' : 'error');
        } catch (error) {
            showToast(error.message || 'Connection check failed.', 'error');
        }
    });

    document.querySelectorAll('[data-runtime-copy]').forEach(button => {
        button.addEventListener('click', async () => {
            const target = document.querySelector(button.dataset.runtimeCopy || '');
            const text = target?.value || '';
            if (!text) return;
            await navigator.clipboard.writeText(text).catch(() => {});
            showToast('Copied.');
        });
    });
})();
