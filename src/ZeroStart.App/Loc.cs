using System.Windows.Markup;
using ZeroStart.Core.Localization;

namespace ZeroStart.App;

/// <summary>
/// Texto bilingüe en XAML: <c>Text="{l:T 'Abrir', 'Open'}"</c> (con <c>xmlns:l="clr-namespace:ZeroStart.App"</c>).
/// Se resuelve una vez al cargar el XAML con el idioma fijado al arrancar (<see cref="L"/>).
/// </summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string es, string en) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(es, en);
}
