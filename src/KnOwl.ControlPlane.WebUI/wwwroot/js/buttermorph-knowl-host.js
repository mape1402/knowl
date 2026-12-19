(function () {
    let activeRedirectUrl = "";
    let activeFrame = null;
    const dialog = document.getElementById('knowl-designer-dialog');
    const frameContainer = dialog?.querySelector('[data-knowl-designer-frame-container]');
    const savedMessages = new Set([
        'ButterMorphDesignerSaved', 'ButterMorphSchemaTypeDesignerSaved',
        'ButterMorphFieldMetadataDesignerSaved', 'ButterMorphPayloadSchemaDesignerSaved',
        'ButterMorphSchemaDesignerSaved', 'ButterMorphValidationDesignerSaved',
        'ButterMorphLanguageTypeBundleSaved', 'ButterMorphLanguageTypeMappingsSaved'
    ]);

    function isActiveMessage(event) {
        return event.origin === window.location.origin && !!activeFrame && event.source === activeFrame.contentWindow;
    }

    function initializeFrameKeyboard(frame) {
        frame.addEventListener('load', () => {
            try {
                const editor = frame.contentDocument;
                if (editor?.head && !editor.getElementById('knowl-frame-styles')) {
                    const styles = editor.createElement('link');
                    styles.id = 'knowl-frame-styles';
                    styles.rel = 'stylesheet';
                    styles.href = window.location.origin + '/css/knowl-buttermorph-frame.css';
                    editor.head.append(styles);
                }
                if ((frame.src || '').split('?')[0].endsWith('/payload-schema/designer')) {
                    const version = editor?.getElementById('SchemaVersion');
                    if (version) {
                        version.value = 'Draft';
                        version.type = 'hidden';
                        const label = version.parentElement?.querySelector('label');
                        if (label) label.textContent = 'State';
                        const state = editor.createElement('span');
                        state.textContent = 'Draft';
                        state.className = 'form-control';
                        version.parentElement.append(state);
                    }
                }
                editor?.addEventListener('keydown', event => {
                    if (activeFrame !== frame || dialog.hidden || event.defaultPrevented) return;
                    if (event.key !== 'Escape' && event.key !== 'Tab') return;
                    const nestedDialog = [...editor.querySelectorAll('[aria-modal="true"],dialog[open],.modal.show')]
                        .some(element => !element.hidden && element.getClientRects().length > 0);
                    if (nestedDialog) return;
                    if (event.key === 'Escape') {
                        event.preventDefault();
                        dialog.close();
                    }
                    if (event.key !== 'Tab') return;
                    const controls = [...editor.querySelectorAll('a[href],button:not([disabled]),input:not([disabled]):not([type="hidden"]),select:not([disabled]),textarea:not([disabled]),[tabindex]:not([tabindex="-1"])')]
                        .filter(element => element.tabIndex >= 0 && element.getClientRects().length > 0 && editor.defaultView.getComputedStyle(element).visibility !== 'hidden');
                    if ((!event.shiftKey && editor.activeElement === controls[controls.length - 1]) ||
                        (event.shiftKey && editor.activeElement === controls[0])) {
                        event.preventDefault();
                        const target = '[data-z-dialog-close]';
                        dialog.querySelector(target)?.focus();
                    }
                });
            } catch {
                // A custom cross-origin frame retains its shared header's close control.
            }
        });
    }

    function openFrame(url, settings = {}) {
        const opener = document.activeElement;
        if (!window.ButterMorphHost?.openFrame) {
            window.location.href = url;
            return null;
        }
        if (activeFrame && dialog && !dialog.hidden) dialog.close();
        syncThemeMode();
        // Keep ButterMorph's frame creation, load handlers and session registration intact.
        const frame = window.ButterMorphHost.openFrame(url, settings);
        activeFrame = frame;
        if (!frame || !frameContainer || typeof dialog?.open !== 'function') return frame;
        initializeFrameKeyboard(frame);
        const libraryDialog = frame.closest('[role="dialog"]');
        frame.classList.add('knowl-designer-frame');
        frame.tabIndex = 0;
        frame.title = settings.title || 'ButterMorph';
        frameContainer.replaceChildren(frame);
        libraryDialog?.remove();
        document.getElementById('knowl-designer-dialog-title').textContent = frame.title;
        dialog.open(opener);
        return frame;
    }

    dialog?.addEventListener('zoorce:dialog:close', () => {
        if (activeFrame) window.ButterMorphHost?.closeFrame?.();
        frameContainer?.replaceChildren();
        activeFrame = null;
        activeRedirectUrl = '';
    });
    document.addEventListener('focusin', event => {
        if (!activeFrame || !dialog || dialog.hidden || dialog.contains(event.target)) return;
        dialog.querySelector('[data-z-dialog-close]')?.focus();
    });
    window.addEventListener('message', event => {
        if (!isActiveMessage(event) || !savedMessages.has(event.data?.type)) return;
        const completedFrame = activeFrame;
        // A timer runs after all message listeners; microtasks can run between listeners.
        window.setTimeout(() => { if (activeFrame === completedFrame && dialog && !dialog.hidden) dialog.close(); }, 0);
    });
    window.KnOwlDesignerHost = Object.freeze({ openFrame, isActiveMessage });

    function openDesigner(url, title) {
        if (!window.ButterMorphHost) {
            window.location.href = url;
            return;
        }

        const redirectUrl = activeRedirectUrl;
        openFrame(url, {
            title: title || "ButterMorph",
            width: 1280,
            height: 840
        });
        activeRedirectUrl = redirectUrl;
    }

    function currentThemeMode() {
        return document.documentElement.dataset.knowlTheme ||
            document.documentElement.dataset.bsTheme ||
            "light";
    }

    function syncThemeMode() {
        window.ButterMorphHost?.setThemeMode?.(currentThemeMode());
    }

    function initializeOpenButtons() {
        document.querySelectorAll("[data-buttermorph-url]").forEach(function (button) {
            if (button.hasAttribute("data-buttermorph-payload-context")) {
                return;
            }

            button.addEventListener("click", function () {
                const url = button.getAttribute("data-buttermorph-url");
                const title = button.getAttribute("data-buttermorph-title") || "ButterMorph";
                activeRedirectUrl = button.getAttribute("data-buttermorph-redirect-url") || "";
                if (url) {
                    openDesigner(url, title);
                }
            });
        });
    }

    async function loadDraftSchema(contextKey) {
        const response = await fetch("/Contracts/ButterMorphDrafts?handler=PayloadSchema&context=" + encodeURIComponent(contextKey), {
            cache: "no-store"
        });

        if (!response.ok) {
            return "";
        }

        const payload = await response.json();
        return payload.payloadSchemaJson || "";
    }

    function initializePayloadDesigner() {
        const buttons = document.querySelectorAll("[data-buttermorph-payload-context]");
        if (!buttons.length) {
            return;
        }

        buttons.forEach(function (button) {
            button.addEventListener("click", function () {
                const url = button.getAttribute("data-buttermorph-url");
                const title = button.getAttribute("data-buttermorph-title") || "Schema Designer";
                activeRedirectUrl = button.getAttribute("data-buttermorph-redirect-url") || "";
                if (url) {
                    openDesigner(url, title);
                }
            });
        });

        window.addEventListener("message", async function (event) {
            if (!isActiveMessage(event) || !event.data || event.data.type !== "ButterMorphPayloadSchemaDesignerSaved") {
                return;
            }

            const button = Array.from(buttons).find(function (candidate) {
                return candidate.getAttribute("data-buttermorph-payload-context") === event.data.contextKey;
            });
            if (!button) {
                return;
            }

            const contextKey = button.getAttribute("data-buttermorph-payload-context");
            const targetId = button.getAttribute("data-buttermorph-payload-target") || "payload-schema-json";
            const hiddenSchema = document.getElementById(targetId);
            const status = (button.closest(".event-schema-block") || document).querySelector("[data-buttermorph-payload-status]");
            const schema = await loadDraftSchema(contextKey);
            if (schema && hiddenSchema) {
                hiddenSchema.value = schema;
                const summary = button.closest('form')?.querySelector('[data-knowl-schema-validation="' + targetId + '"]');
                if (summary) {
                    summary.replaceChildren();
                    summary.classList.remove('validation-summary-errors');
                    summary.classList.add('validation-summary-valid');
                }
                if (status) {
                    status.textContent = "Schema captured from ButterMorph.";
                    status.classList.remove("text-danger");
                    status.classList.add("text-success");
                }
            }
        });

        const form = buttons[0].closest("form") || document.getElementById("event-editor-form");
        if (form) {
            form.addEventListener("submit", function (event) {
                const hiddenSchema = document.getElementById("payload-schema-json");
                const status = (document.querySelector("[data-buttermorph-payload-target='payload-schema-json']")?.closest(".event-schema-block") || document)
                    .querySelector("[data-buttermorph-payload-status]");
                if (!hiddenSchema || hiddenSchema.value.trim()) {
                    return;
                }

                event.preventDefault();
                if (status) {
                    status.textContent = "Capture the payload schema in ButterMorph before saving.";
                    status.classList.remove("text-success");
                    status.classList.add("text-danger");
                }
            });
        }
    }

    function initializeRedirectMessages() {
        const redirectNode = document.querySelector("[data-buttermorph-redirect-url]");
        const fallbackRedirectUrl = redirectNode ? redirectNode.getAttribute("data-buttermorph-redirect-url") : "";
        const handlesEventCreate = document.querySelector("[data-buttermorph-event-create]");
        const handlesCommandCreate = document.querySelector("[data-buttermorph-command-create]");
        if (!fallbackRedirectUrl && !handlesEventCreate && !handlesCommandCreate) {
            return;
        }

        window.addEventListener("message", async function (event) {
            if (!isActiveMessage(event) || !event.data) {
                return;
            }

            const type = event.data.type || "";
            const contextKey = event.data.contextKey || "";
            const redirectUrl = activeRedirectUrl || fallbackRedirectUrl;
            if (type === "ButterMorphPayloadSchemaDesignerSaved" && contextKey.indexOf("event:new:") === 0) {
                const response = await fetch("/Contracts/ButterMorphDrafts?handler=CreatedEvent&context=" + encodeURIComponent(contextKey), {
                    cache: "no-store"
                });
                if (response.ok) {
                    const payload = await response.json();
                    if (payload.redirectUrl) {
                        window.location.href = payload.redirectUrl;
                    }
                }
                return;
            }

            if (type === "ButterMorphPayloadSchemaDesignerSaved" && contextKey.indexOf("command:new:") === 0) {
                const response = await fetch("/Contracts/ButterMorphDrafts?handler=CreatedCommand&context=" + encodeURIComponent(contextKey), {
                    cache: "no-store"
                });
                if (response.ok) {
                    const payload = await response.json();
                    if (payload.redirectUrl) {
                        window.location.href = payload.redirectUrl;
                    }
                }
                return;
            }

            if (type === "ButterMorphSchemaTypeDesignerSaved" ||
                type === "ButterMorphFieldMetadataDesignerSaved" ||
                (redirectUrl && type === "ButterMorphPayloadSchemaDesignerSaved")) {
                window.location.href = redirectUrl;
            }
        });
    }

    document.addEventListener("DOMContentLoaded", function () {
        syncThemeMode();
        initializeOpenButtons();
        initializePayloadDesigner();
        initializeRedirectMessages();
    });
}());
