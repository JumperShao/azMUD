using System.Xml;
using System.Xml.Linq;

namespace AzMud.Import.Cmud;

/// <summary>
/// Lenient reader/editor for the pkg <c>options</c> column (<c>&lt;opt&gt;&lt;tag&gt;value&lt;/tag&gt;...&lt;/opt&gt;</c>).
/// Tag names are matched case-insensitively (samples contain both <c>&lt;host&gt;</c> and <c>&lt;Host&gt;</c>).
/// Unless a value is changed, <see cref="ToString"/> returns the original text byte for byte.
/// </summary>
internal sealed class OptionsXml
{
    private readonly List<(string Name, string Value, string? OriginalXml)> _entries = new();
    private readonly string? _original;
    private bool _dirty;

    private OptionsXml(string? original) => _original = original;

    /// <summary>True when the text was present but could not be parsed; it is then kept opaque.</summary>
    public bool IsInvalid { get; private set; }

    public IEnumerable<(string Name, string Value)> Entries => _entries.Select(e => (e.Name, e.Value));

    public static OptionsXml Parse(string? text)
    {
        var o = new OptionsXml(text);
        if (string.IsNullOrWhiteSpace(text)) return o;
        XElement? root = null;
        try
        {
            root = XElement.Parse(text, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException)
        {
            try { root = XElement.Parse("<root>" + text + "</root>", LoadOptions.PreserveWhitespace); }
            catch (XmlException) { o.IsInvalid = true; return o; }
        }

        // Normally the root is <opt>; if wrapped, descend into a single <opt> child.
        if (!string.Equals(root.Name.LocalName, "opt", StringComparison.OrdinalIgnoreCase))
        {
            var opt = root.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, "opt", StringComparison.OrdinalIgnoreCase));
            if (opt is not null && root.Elements().Count() == 1) root = opt;
        }
        foreach (var e in root.Elements())
            o._entries.Add((e.Name.LocalName, e.Value, e.ToString(SaveOptions.DisableFormatting)));
        return o;
    }

    public string? Get(string name)
    {
        foreach (var e in _entries)
            if (string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)) return e.Value;
        return null;
    }

    public bool Has(string name) => Get(name) is not null;

    /// <summary>Sets a tag value (null removes the tag). Existing tag spelling is kept.</summary>
    public void Set(string name, string? value)
    {
        if (IsInvalid) return;
        var i = _entries.FindIndex(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        if (value is null)
        {
            if (i < 0) return;
            _entries.RemoveAt(i);
            _dirty = true;
            return;
        }
        if (i >= 0)
        {
            if (_entries[i].Value == value) return;
            _entries[i] = (_entries[i].Name, value, null);
        }
        else _entries.Add((name, value, null));
        _dirty = true;
    }

    /// <summary>The XML text, or null/empty in the same form as the original when there are no tags.</summary>
    public override string ToString()
    {
        if (!_dirty || IsInvalid) return _original ?? "";
        if (_entries.Count == 0) return "";
        var sb = new System.Text.StringBuilder("<opt>");
        foreach (var (name, value, xml) in _entries)
            sb.Append(xml ?? new XElement(name, value).ToString(SaveOptions.DisableFormatting));
        sb.Append("</opt>");
        return sb.ToString();
    }

    /// <summary>Like <see cref="ToString"/>, but preserves the original's NULL-ness.</summary>
    public string? ToColumnValue() => !_dirty ? _original : ToString();
}
