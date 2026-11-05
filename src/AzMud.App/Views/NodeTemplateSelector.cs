using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Metadata;

namespace AzMud.App.Views;

/// <summary>
/// Picks a template by the data's type name (<c>AliasNodeViewModel</c>...), so one region of the settings editor (the
/// Name row, the Script Text tab, the More panel) can have a template per setting kind. Types without one get
/// <see cref="Fallback"/> (or nothing).
/// </summary>
public sealed class NodeTemplateSelector : IDataTemplate
{
    [Content]
    public Dictionary<string, IDataTemplate> Templates { get; } = new(StringComparer.Ordinal);

    public IDataTemplate? Fallback { get; set; }

    public Control? Build(object? param)
    {
        if (param is null) return null;
        for (var type = param.GetType(); type is not null; type = type.BaseType)
            if (Templates.TryGetValue(type.Name, out var template))
                return template.Build(param);
        return Fallback?.Build(param) ?? new Panel();
    }

    public bool Match(object? data) => data is not null;
}
