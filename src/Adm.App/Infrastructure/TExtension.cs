using System.Windows.Markup;
using Adm.Core.Localization;

namespace Adm.App.Infrastructure;

/// <summary>Localized text in XAML: <c>Text="{l:T Key}"</c>. The language is fixed at start-up.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension : MarkupExtension
{
    public TExtension()
    {
    }

    public TExtension(string key)
    {
        Key = key;
    }

    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.T(Key);
}
