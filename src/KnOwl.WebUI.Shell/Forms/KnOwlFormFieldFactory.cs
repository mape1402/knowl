using System.Globalization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Zoorce.Web.UI.Forms;

namespace KnOwl.WebUI.Shell.Forms;

/// <summary>Adapts existing MVC metadata and attempted values into typed shared form options.</summary>
public sealed class KnOwlFormFieldFactory
{
    /// <summary>Creates a field with the full binding name, attempted value, validation copy and existing options.</summary>
    public ZoorceFieldOptions Create(ModelExpression expression, ViewDataDictionary viewData, KnOwlFormFieldSettings settings)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(viewData);
        ArgumentNullException.ThrowIfNull(settings);
        var name = viewData.TemplateInfo.GetFullHtmlFieldName(expression.Name);
        var kind = settings.Kind is null or KnOwlFormFieldKind.Auto
            ? expression.Metadata.ModelType == typeof(bool) || expression.Metadata.ModelType == typeof(bool?)
                ? KnOwlFormFieldKind.Checkbox : KnOwlFormFieldKind.Text
            : settings.Kind.Value;
        var choices = settings.Choices.ToArray();
        var emptyChoice = choices.FirstOrDefault(choice => choice.Value == string.Empty);
        var value = Convert.ToString(expression.Model, CultureInfo.InvariantCulture);
        if (expression.Model is null && kind == KnOwlFormFieldKind.Select)
            value = choices.FirstOrDefault(choice => choice.Selected)?.Value;
        viewData.ModelState.TryGetValue(name, out var state);
        if (state is not null && state.RawValue is not null)
            value = kind == KnOwlFormFieldKind.Checkbox && state.RawValue is string[] values
                ? values.FirstOrDefault() : state.AttemptedValue;
        var enumType = Nullable.GetUnderlyingType(expression.Metadata.ModelType) ?? expression.Metadata.ModelType;
        if (kind == KnOwlFormFieldKind.Select && enumType.IsEnum && value is not null &&
            !choices.Any(choice => string.Equals(choice.Value, value, StringComparison.OrdinalIgnoreCase)) &&
            Enum.TryParse(enumType, value, true, out var enumValue))
        {
            var numeric = Convert.ToString(Convert.ChangeType(enumValue, Enum.GetUnderlyingType(enumType), CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            if (choices.Any(choice => choice.Value == numeric)) value = numeric;
        }
        var errors = state?.Errors.Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
            ? "The value is invalid." : error.ErrorMessage).ToArray() ?? [];
        var label = settings.Label ?? expression.Metadata.DisplayName ?? expression.Metadata.PropertyName ?? expression.Name;
        ZoorceFieldOptions field = kind switch
        {
            KnOwlFormFieldKind.Hidden => new ZoorceHiddenInputOptions(),
            KnOwlFormFieldKind.Checkbox => new ZoorceCheckboxOptions(),
            KnOwlFormFieldKind.TextArea => new ZoorceTextAreaOptions { Rows = settings.Rows, MaximumLength = settings.MaximumLength },
            KnOwlFormFieldKind.Select => new ZoorceSelectOptions
            {
                Choices = choices.Where(choice => choice.Value != string.Empty)
                    .Select(choice => new ZoorceFormChoice(choice.Value ?? choice.Text, choice.Text,
                    Disabled: choice.Disabled, Group: choice.Group?.Name)).ToArray(),
                AllowClear = emptyChoice is not null && !emptyChoice.Disabled
            },
            KnOwlFormFieldKind.Number => new ZoorceNumericInputOptions { Minimum = settings.Minimum, Maximum = settings.Maximum, Step = settings.Step },
            _ => new ZoorceTextInputOptions { MaximumLength = settings.MaximumLength }
        };
        return field with
        {
            Name = name,
            Id = settings.Id ?? TagBuilder.CreateSanitizedId(name, "_"),
            Label = kind == KnOwlFormFieldKind.Checkbox ? null : label,
            Description = settings.Description,
            Placeholder = settings.Placeholder ?? (kind == KnOwlFormFieldKind.Checkbox ? label : kind == KnOwlFormFieldKind.Select ? emptyChoice?.Text : null),
            Value = value,
            Required = kind != KnOwlFormFieldKind.Checkbox && expression.Metadata.IsRequired,
            ReadOnly = settings.ReadOnly,
            Disabled = settings.Disabled,
            State = errors.Length > 0 ? ZoorceFormControlState.Error : ZoorceFormControlState.Default,
            ValidationMessage = errors.Length > 0 ? string.Join(" ", errors) : null
        };
    }
}
