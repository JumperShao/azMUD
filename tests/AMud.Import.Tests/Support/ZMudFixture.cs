using System.Text;

namespace AMud.Import.Tests.Support;

/// <summary>
/// Writes small synthetic zMUD <c>.MUD</c> files in the layout of docs/formats/zmud-mud-file.md, so the importer is tested
/// without the zMUD samples (which are not redistributable and stay in references/).
/// </summary>
internal sealed class ZMudFixture
{
    private readonly MemoryStream _classes = new(), _macros = new(), _aliases = new(), _vars = new(), _paths = new(),
        _triggers = new(), _dirs = new(), _buttons = new();

    public bool Old { get; init; }
    public string? Status { get; set; }

    public ZMudFixture Class(string name, bool enabled = true, bool enableOnConnect = false, bool disableOnConnect = false,
        string comment = "", string parent = "")
    {
        _classes.WriteByte(1);
        Str(_classes, name);
        Bytes(_classes, enabled ? 1 : 0, enableOnConnect ? 1 : 0, disableOnConnect ? 1 : 0, 0);
        Str(_classes, comment);
        Bytes(_classes, 0, 0, 0, 0);
        Str(_classes, parent);
        return this;
    }

    public ZMudFixture Macro(int vk, int shift, string value, string cls = "", bool send = true, bool chain = false, bool enabled = true)
    {
        Bytes(_macros, vk, shift);
        Str(_macros, value);
        Str(_macros, cls);
        Bytes(_macros, 0, send ? 1 : 0, chain ? 1 : 0, 0, enabled ? 1 : 0, 0, 0);
        return this;
    }

    public ZMudFixture Alias(string name, string value, string cls = "", bool enabled = true, string comment = "")
    {
        _aliases.WriteByte(1);
        Str(_aliases, name);
        Str(_aliases, value);
        Str(_aliases, cls);
        Bytes(_aliases, 0, enabled ? 1 : 0);
        Str(_aliases, comment);
        return this;
    }

    public ZMudFixture Variable(string name, string value, string def = "", string cls = "", bool useDefault = false)
    {
        _vars.WriteByte(1);
        Str(_vars, name);
        Str(_vars, value);
        Str(_vars, def);
        Str(_vars, cls);
        Bytes(_vars, useDefault ? 1 : 0, 0, 1, 0, 0);
        return this;
    }

    public ZMudFixture Path(string name, string value, string cls = "")
    {
        _paths.WriteByte(1);
        Str(_paths, name);
        Str(_paths, value);
        Str(_paths, cls);
        Bytes(_paths, 0, 1, 0, 0);
        return this;
    }

    public ZMudFixture Trigger(string pattern, string value, string cls = "", bool newline = true, bool prompt = false, int type = 0,
        bool enabled = true, int unknownByte4 = 0)
    {
        _triggers.WriteByte(1);
        Str(_triggers, pattern);
        Str(_triggers, value);
        Str(_triggers, cls);
        var b = new byte[Old ? 21 : 29];
        b[0] = (byte)(enabled ? 1 : 0);
        b[2] = (byte)(newline ? 1 : 0);
        b[3] = (byte)(type == 2 ? 1 : 0);
        b[4] = (byte)unknownByte4;
        b[6] = (byte)(prompt ? 1 : 0);
        b[11] = b[12] = b[13] = b[14] = 0xFF;
        if (!Old)
        {
            BitConverter.GetBytes(type).CopyTo(b, 19);
            b[25] = 1;
        }
        _triggers.Write(b);
        return this;
    }

    public ZMudFixture Direction(char ch, char rev, int mapDir, string value, string cls = "")
    {
        Bytes(_dirs, ch, rev, mapDir);
        Str(_dirs, value);
        Str(_dirs, cls);
        Bytes(_dirs, 0, 1, 0, 0);
        return this;
    }

    public ZMudFixture Button(string caption, string value, string onCaption = "", string offValue = "", string variable = "",
        bool toggle = false, string image = "")
    {
        _buttons.WriteByte(1);
        foreach (var s in new[] { onCaption, caption, "", value, offValue, variable }) Str(_buttons, s);
        var b = new byte[22];
        b[0] = 60;
        b[2] = 23;
        b[16] = (byte)(toggle ? 1 : 0);
        b[17] = b[18] = 1;
        b[20] = b[21] = 0xFF;
        _buttons.Write(b);
        Str(_buttons, image);
        var tail = new byte[29];
        tail[7] = 7;
        tail[19] = 1;
        tail[26] = 1;
        _buttons.Write(tail);
        return this;
    }

    public byte[] ToBytes()
    {
        var o = new MemoryStream();
        if (Old)
        {
            o.WriteByte(0xE7);
            o.Write(Encoding.Latin1.GetBytes("#;@!%.~>&"));
            Bytes(o, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0xFF, 0xFF, 1, 1, 1);
        }
        else
        {
            Bytes(o, 0, 0, 1);
            o.Write(Encoding.Latin1.GetBytes("#;@!%.~>&/"));
            Bytes(o, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0xFF, 0xFF, 1, 1, 1, 1, 1, 1, 1, 1, 0, 1, 1, 0);
        }
        // Font: Int32 height, ShortString name, UInt16 size, style.
        Bytes(o, 0x3C, 0, 0, 0, 7);
        o.Write(Encoding.Latin1.GetBytes("Courier"));
        Bytes(o, 10, 0, 0);
        o.Write(_classes.ToArray());
        o.WriteByte(0);
        o.Write(_macros.ToArray());
        Bytes(o, 0, 0);
        foreach (var list in new[] { _aliases, _vars, _paths, _triggers })
        {
            o.Write(list.ToArray());
            o.WriteByte(0);
        }
        o.Write(_dirs.ToArray());
        o.WriteByte(0);
        o.WriteByte(0); // the list that is always empty
        o.Write(_buttons.ToArray());
        o.WriteByte(2);
        if (Status is { } status)
        {
            o.WriteByte(1);
            Str(o, status);
            Str(o, "");
        }
        else o.WriteByte(0);
        // Something like the undecoded tail (colours...), so files are not shorter than real ones.
        o.Write(new byte[64]);
        return o.ToArray();
    }

    public string WriteTemp(string name = "test.mud")
    {
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "amud-zmud-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = System.IO.Path.Combine(dir, name);
        File.WriteAllBytes(path, ToBytes());
        return path;
    }

    private static void Str(Stream s, string text)
    {
        var b = Encoding.Latin1.GetBytes(text);
        s.WriteByte((byte)(b.Length & 0xFF));
        s.WriteByte((byte)(b.Length >> 8));
        if (b.Length == 0) return;
        s.Write(b);
        s.WriteByte(0);
    }

    private static void Bytes(Stream s, params int[] values)
    {
        foreach (var v in values) s.WriteByte((byte)v);
    }
}
