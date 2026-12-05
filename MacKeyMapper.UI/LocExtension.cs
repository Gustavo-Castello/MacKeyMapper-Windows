using System;
using System.Windows.Markup;
using MacKeyMapper.Core;

namespace MacKeyMapper.UI;

/// <summary>
/// Extensão de marcação para XAML: <c>Text="{local:Loc win.title}"</c> mostra o texto
/// do idioma atual (ver <see cref="Loc"/>).
/// </summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class LocExtension : MarkupExtension
{
    public LocExtension() { }
    public LocExtension(string key) { Key = key; }

    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.T(Key);
}
