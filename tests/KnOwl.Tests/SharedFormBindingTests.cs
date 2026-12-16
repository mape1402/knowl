using System.Globalization;
using System.Text.Encodings.Web;
using KnOwl.WebUI.Shell.Forms;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Zoorce.Web.UI.Forms;

namespace KnOwl.Tests;

/// <summary>Verifies the MVC submission contract retained by shared fields.</summary>
public sealed class SharedFormBindingTests
{
    [Fact]
    public void Empty_select_choice_becomes_a_clearable_placeholder()
    {
        var field = Assert.IsType<ZoorceSelectOptions>(_fields.Create(Expression("Filter", ""), CreateView(),
            new() { Kind = KnOwlFormFieldKind.Select, Choices = [new("All", ""), new("Pending", "0")] }));
        Assert.Equal("All", field.Placeholder); Assert.True(field.AllowClear);
        Assert.Equal("0", Assert.Single(field.Choices).Value);
    }

    [Fact]
    public void Nullable_enum_attempted_name_matches_numeric_MVC_choices()
    {
        var expression = new ModelExpression("Decision", _metadata.GetModelExplorerForType(typeof(KnOwl.ControlPlane.Design.Core.ContractReviewDecision?), KnOwl.ControlPlane.Design.Core.ContractReviewDecision.Approved));
        var view = CreateView(); view.ModelState.SetModelValue("Decision", "Approved", "Approved");
        var field = Assert.IsType<ZoorceSelectOptions>(_fields.Create(expression, view,
            new() { Kind = KnOwlFormFieldKind.Select, Choices = [new("All", ""), new("Pending", "0"), new("Approved", "1")] }));
        Assert.Equal("1", field.Value); Assert.False(field.Required);
    }

    private readonly EmptyModelMetadataProvider _metadata = new();
    private readonly KnOwlFormFieldFactory _fields = new();

    [Theory]
    [InlineData("attempted")]
    [InlineData("")]
    public void Attempted_value_wins_over_the_current_model_including_empty_input(string attempted)
    {
        var view = CreateView();
        view.ModelState.SetModelValue("Name", attempted, attempted);
        var field = _fields.Create(Expression("Name", "model"), view, new());
        Assert.Equal(attempted, field.Value);
    }

    [Fact]
    public void Nested_template_prefix_preserves_full_binding_name_and_validation()
    {
        var view = CreateView();
        view.TemplateInfo.HtmlFieldPrefix = "Input";
        view.ModelState.SetModelValue("Input.Name", "invalid", "invalid");
        view.ModelState.AddModelError("Input.Name", "Name is invalid.");
        var field = _fields.Create(Expression("Name", "old"), view, new());
        Assert.Equal("Input.Name", field.Name);
        Assert.Equal("Input_Name", field.Id);
        Assert.Equal("invalid", field.Value);
        Assert.Equal(ZoorceFormControlState.Error, field.State);
        Assert.Equal("Name is invalid.", field.ValidationMessage);
    }

    [Fact]
    public void Hidden_schema_keeps_its_existing_script_id_and_model_state_value()
    {
        var view = CreateView();
        view.ModelState.SetModelValue("PayloadSchemaJson", "{\"type\":\"object\"}", "{\"type\":\"object\"}");
        var field = Assert.IsType<ZoorceHiddenInputOptions>(_fields.Create(Expression("PayloadSchemaJson", "old"), view,
            new() { Kind = KnOwlFormFieldKind.Hidden, Id = "payload-schema-json" }));
        Assert.Equal("payload-schema-json", field.Id);
        Assert.Equal("PayloadSchemaJson", field.Name);
        Assert.Equal("{\"type\":\"object\"}", field.Value);
    }

    [Fact]
    public void Boolean_model_does_not_force_a_true_checkbox_value()
    {
        var field = Assert.IsType<ZoorceCheckboxOptions>(_fields.Create(Expression("IsActive", false), CreateView(), new()));
        Assert.False(field.Required);
        Assert.Equal("False", field.Value);
        Assert.Null(field.Label);
        Assert.Equal("IsActive", field.Placeholder);
    }

    [Fact]
    public void Posted_checkbox_and_false_companion_preserve_the_first_true_value()
    {
        var view = CreateView();
        view.ModelState.SetModelValue("IsActive", new[] { "true", "false" }, "true,false");
        var field = _fields.Create(Expression("IsActive", false), view, new());
        Assert.Equal("true", field.Value);
    }

    [Fact]
    public void Attempted_select_value_wins_over_selected_server_choice()
    {
        var view = CreateView();
        view.ModelState.SetModelValue("Environment", "qa", "qa");
        var field = Assert.IsType<ZoorceSelectOptions>(_fields.Create(Expression("Environment", "dev"), view,
            new() { Kind = KnOwlFormFieldKind.Select, Choices = [new("Development", "dev", true), new("QA", "qa")] }));
        Assert.Equal("qa", field.Value);
        Assert.Equal(["dev", "qa"], field.Choices.Select(choice => choice.Value));
    }

    [Theory]
    [InlineData(KnOwlFormFieldKind.TextArea, typeof(ZoorceTextAreaOptions))]
    [InlineData(KnOwlFormFieldKind.Number, typeof(ZoorceNumericInputOptions))]
    public void Existing_multiline_and_numeric_inputs_keep_their_typed_field(KnOwlFormFieldKind kind, Type expectedType)
    {
        var field = _fields.Create(Expression("Input.Value", "current"), CreateView(),
            new() { Kind = kind, Rows = 2, MaximumLength = 1000, ReadOnly = true, Minimum = 0, Maximum = 100, Step = 1 });
        Assert.IsType(expectedType, field);
        Assert.Equal("Input.Value", field.Name);
        Assert.True(field.ReadOnly);
        if (field is ZoorceTextAreaOptions area)
        {
            Assert.Equal(2, area.Rows);
            Assert.Equal(1000, area.MaximumLength);
        }
        if (field is ZoorceNumericInputOptions number)
        {
            Assert.Equal(0, number.Minimum);
            Assert.Equal(100, number.Maximum);
            Assert.Equal(1, number.Step);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Checkbox_false_companion_is_submitted_only_when_the_field_is_enabled(bool disabled)
    {
        var helper = new CapturingComponents();
        var tag = new KnOwlFieldTagHelper(helper, _fields)
        {
            For = Expression("IsActive", true), Disabled = disabled,
            ViewContext = new ViewContext { ViewData = CreateView() }
        };
        var output = new TagHelperOutput("knowl-field", new TagHelperAttributeList(),
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        await tag.ProcessAsync(new TagHelperContext(new TagHelperAttributeList(), new Dictionary<object, object>(), "field"), output);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        output.Content.WriteTo(writer, HtmlEncoder.Default);
        Assert.Equal(!disabled, writer.ToString().Contains("value=\"false\"", StringComparison.Ordinal));
        Assert.Equal(tag.ViewContext, helper.Context);
        Assert.Equal("ZoorceCheckbox", helper.Name);
    }

    private ViewDataDictionary CreateView() => new(_metadata, new ModelStateDictionary());
    private ModelExpression Expression(string name, object value)
        => new(name, _metadata.GetModelExplorerForType(value.GetType(), value));

    private sealed class CapturingComponents : IViewComponentHelper, IViewContextAware
    {
        public string? Name { get; private set; }
        public ViewContext? Context { get; private set; }
        public void Contextualize(ViewContext viewContext) => Context = viewContext;
        public Task<IHtmlContent> InvokeAsync(string name, object? arguments)
        {
            Name = name;
            return Task.FromResult<IHtmlContent>(new HtmlString("shared-field"));
        }
        public Task<IHtmlContent> InvokeAsync(Type componentType, object? arguments) => throw new NotSupportedException();
    }
}
