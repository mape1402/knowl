(function () {
    let activeRedirectUrl = "";
    let activeFrame = null;
    let activeWindow = null;
    const acceptedMessages = new WeakSet();
    const savedMessages = new Set([
        'ButterMorphDesignerSaved', 'ButterMorphSchemaTypeDesignerSaved',
        'ButterMorphFieldMetadataDesignerSaved', 'ButterMorphPayloadSchemaDesignerSaved',
        'ButterMorphSchemaDesignerSaved', 'ButterMorphValidationDesignerSaved',
        'ButterMorphLanguageTypeBundleSaved', 'ButterMorphLanguageTypeMappingsSaved'
    ]);

    function isActiveMessage(event) {
        return acceptedMessages.has(event) && event.source === activeWindow;
    }

    function openFrame(url, settings = {}) {
        if (!window.ButterMorphHost?.openFrame) {
            window.location.href = url;
            return null;
        }
        syncThemeMode();
        activeFrame = window.ButterMorphHost.openFrame(url, settings);
        activeWindow = activeFrame?.contentWindow || null;
        return activeFrame;
    }

    // Load this adapter before the native host library to validate completion
    // before it disposes the popup. Page callbacks consume the same event.
    window.addEventListener('message', event => {
        if (event.origin !== window.location.origin || !activeFrame?.isConnected || event.source !== activeWindow) return;
        acceptedMessages.add(event);
        if (!savedMessages.has(event.data?.type)) return;
        const completedFrame = activeFrame;
        window.setTimeout(() => {
            acceptedMessages.delete(event);
            if (activeFrame === completedFrame) {
                activeFrame = null;
                activeWindow = null;
            }
        }, 0);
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
        const rememberSaved = message => {
            try { window.sessionStorage.setItem('knowl-designer-saved', message); }
            catch { /* The redirect remains valid without session storage. */ }
        };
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
                        rememberSaved('Event saved.');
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
                        rememberSaved('Command saved.');
                        window.location.href = payload.redirectUrl;
                    }
                }
                return;
            }

            if (type === "ButterMorphSchemaTypeDesignerSaved" ||
                type === "ButterMorphFieldMetadataDesignerSaved" ||
                (redirectUrl && type === "ButterMorphPayloadSchemaDesignerSaved")) {
                if (type === "ButterMorphSchemaTypeDesignerSaved") rememberSaved('Type saved.');
                if (type === "ButterMorphFieldMetadataDesignerSaved") rememberSaved('Custom field saved.');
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
