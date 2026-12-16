# Shared Razor field binding

UI composition registers `KnOwlFormFieldFactory` and exposes `KnOwlFieldTagHelper`.
Import the shell's tag helpers in the consuming Razor view imports:

```razor
@addTagHelper *, KnOwl.WebUI.Shell
<knowl-field asp-for="Input.Name" />
<knowl-field asp-for="Input.Comment" kind="TextArea" rows="2" />
<knowl-field asp-for="PayloadSchemaJson" kind="Hidden" id="payload-schema-json" />
```

The factory uses MVC's full template prefix and metadata, then gives ModelState
attempted values precedence over the current model, including empty strings.
Validation messages remain encoded by the typed shared field. Labels, IDs, length,
placeholder, readonly/disabled states and existing server choices can be supplied
without changing the PageModel or handler contract. A checkbox does not become
HTML-required merely because its non-nullable boolean metadata is required; its
unchecked `false` companion is emitted only while enabled. Posted `true,false`
uses MVC's first value. Existing native forms retain their antiforgery protection.

Supported kinds map to named Zoorce TextInput, TextArea, HiddenInput, Checkbox,
Select and NumericInput components. UI registration remains optional; headless
modules do not acquire a shared UI dependency.

EC-30's 11 focused tests passed on net10.0, covering nested binding/validation,
attempted and hidden values, boolean/selection behavior, typed multiline/numeric
options and the enabled-only false companion. Evidence:
`artifacts/authoring-tests/form-binding.trx` in the feature context. EC-31/32 apply
the composition to existing pages and qualify actual routed submissions.

No schema or infrastructure change is required. Rollback restores the prior UI
package, retaining the same names and server handlers.
