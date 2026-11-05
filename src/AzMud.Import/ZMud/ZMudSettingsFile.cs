using System.Text;

namespace AzMud.Import.ZMud;

/// <summary>The two layouts of a zMUD <c>.MUD</c> settings file seen so far (docs/formats/zmud-mud-file.md §2).</summary>
public enum ZMudLayout
{
    /// <summary>
    /// First byte <c>0x00</c>: <c>00 kind 01</c>, then ten special characters. Written by the zMUD 5–7 era files shipped
    /// with zMUD 7.21 (<c>Sample.mud</c>, <c>default.mud</c>, <c>global.mud</c>, <c>Tell.mud</c>).
    /// </summary>
    Current,

    /// <summary>
    /// First byte <c>0xE7</c>, then nine special characters: an older layout (<c>Gossip.mud</c>, <c>Group.mud</c>), whose
    /// triggers are 8 bytes shorter.
    /// </summary>
    Old,
}

/// <summary>A class folder record. <see cref="Name"/> is the full path with zMUD's <c>|</c> separator.</summary>
public sealed record ZMudClassRecord(string Name, bool Enabled, bool EnableOnConnect, bool DisableOnConnect, string Comment, string Parent);

/// <summary>A macro key: the Windows virtual-key code and the Delphi <c>TShiftState</c> byte (1 Shift, 2 Alt, 4 Ctrl).</summary>
public sealed record ZMudMacroRecord(int VirtualKey, int Shift, string Value, string Class, bool Send, bool DaisyChain, bool Enabled);

/// <summary>An alias.</summary>
public sealed record ZMudAliasRecord(string Name, string Value, string Class, bool Enabled, string Comment);

/// <summary>A variable. <see cref="UseDefault"/>: the value is reset to <see cref="Default"/> when the file loads.</summary>
public sealed record ZMudVariableRecord(string Name, string Value, string Default, string Class, bool UseDefault, bool Enabled);

/// <summary>A named speedwalk path.</summary>
public sealed record ZMudPathRecord(string Name, string Value, string Class, bool Enabled);

/// <summary>
/// A trigger. <see cref="Type"/> is cMUD's trigger state type (0 pattern, 2 alarm, ...; <see cref="Cmud.CmudTriggerStateType"/>);
/// the old layout has no type (0).
/// </summary>
public sealed record ZMudTriggerRecord(string Pattern, string Value, string Class, bool Enabled, bool OnNewline, bool OnPrompt, int Type);

/// <summary>A speedwalk direction: its character, the reverse character, cMUD's map direction code and the commands.</summary>
public sealed record ZMudDirectionRecord(char Character, char Reverse, int MapDirection, string Value, string Class, bool Enabled);

/// <summary>
/// A button. A toggle shows <see cref="Caption"/> when up (off) and <see cref="OnCaption"/> (or the caption) when down;
/// <see cref="Value"/> runs when it is pressed (turned on) and <see cref="OffValue"/> when it is turned off.
/// </summary>
public sealed record ZMudButtonRecord(string OnCaption, string Caption, string Text3, string Value, string OffValue, string Variable,
    int Width, int Height, bool Toggle, string Image);

/// <summary>The status line (<c>#STATUS</c>) and the text it showed when the file was saved.</summary>
public sealed record ZMudStatusRecord(string Expression, string LastText);

/// <summary>
/// The settings decoded from a zMUD binary settings file (<c>*.MUD</c>): classes, macros, aliases, variables, paths,
/// triggers, directions, buttons and the status line, in file order. What follows the status line (child windows, colours,
/// the speed menu, tab completion, preferences) is not decoded. The layout is reverse-engineered from the files shipped
/// with zMUD 7.21; see docs/formats/zmud-mud-file.md.
/// </summary>
public sealed class ZMudSettingsFile
{
    /// <summary>The file layout.</summary>
    public ZMudLayout Layout { get; init; }

    /// <summary>The second byte of the current layout: 0 a character file, 2 <c>global.mud</c>, 3 a child window, 8 <c>default.mud</c> (INFERRED).</summary>
    public int FileKind { get; init; }

    /// <summary>The special characters (command <c>#</c>, separator <c>;</c>, variable <c>@</c>, ...), as stored.</summary>
    public string SpecialCharacters { get; init; } = "";

    /// <summary>The output font name and size.</summary>
    public string FontName { get; init; } = "";

    /// <summary>The output font size in points.</summary>
    public int FontSize { get; init; }

    /// <summary>The class folders, parents first.</summary>
    public List<ZMudClassRecord> Classes { get; } = new();

    /// <summary>The macro keys.</summary>
    public List<ZMudMacroRecord> Macros { get; } = new();

    /// <summary>The aliases.</summary>
    public List<ZMudAliasRecord> Aliases { get; } = new();

    /// <summary>The variables.</summary>
    public List<ZMudVariableRecord> Variables { get; } = new();

    /// <summary>The named speedwalk paths.</summary>
    public List<ZMudPathRecord> Paths { get; } = new();

    /// <summary>The triggers and alarms, in the order zMUD tests them.</summary>
    public List<ZMudTriggerRecord> Triggers { get; } = new();

    /// <summary>The speedwalk directions.</summary>
    public List<ZMudDirectionRecord> Directions { get; } = new();

    /// <summary>The buttons, in button-bar order.</summary>
    public List<ZMudButtonRecord> Buttons { get; } = new();

    /// <summary>The status line, if the file has one.</summary>
    public ZMudStatusRecord? Status { get; set; }

    /// <summary>
    /// Fixed bytes whose meaning is not known and that differ from every sample (e.g. a trigger option that no sample
    /// sets): "trigger ^foo: byte 4 = 01". The importer reports them so they can be decoded later.
    /// </summary>
    public List<string> UnknownBytes { get; } = new();

    /// <summary>Byte offset where decoding stopped (the first undecoded byte).</summary>
    public int DecodedLength { get; private set; }

    /// <summary>The zMUD text encoding (Windows ANSI; Latin-1 is the portable approximation).</summary>
    internal static readonly Encoding Text = Encoding.Latin1;

    /// <summary>True when <paramref name="head"/> starts like a zMUD settings file (either layout, with a font record).</summary>
    public static bool LooksLikeMud(ReadOnlySpan<byte> head)
    {
        if (head.Length < 40) return false;
        int start;
        if (head[0] == 0x00 && head[2] == 0x01) start = 13;
        else if (head[0] == 0xE7) start = 10;
        else return false;
        return FindFont(head, start, out _, out _, out _);
    }

    /// <summary>Reads a file.</summary>
    /// <exception cref="FormatException">The bytes are not a zMUD settings file this reader understands.</exception>
    public static ZMudSettingsFile Read(string path) => Parse(File.ReadAllBytes(path));

    /// <summary>Decodes the bytes of a <c>.MUD</c> file.</summary>
    /// <exception cref="FormatException">The bytes are not a zMUD settings file this reader understands.</exception>
    public static ZMudSettingsFile Parse(byte[] data)
    {
        if (data.Length < 40) throw new FormatException("The file is too short to be a zMUD settings file.");
        ZMudLayout layout;
        int kind, start;
        string special;
        if (data[0] == 0x00 && data[2] == 0x01)
        {
            layout = ZMudLayout.Current;
            kind = data[1];
            special = Text.GetString(data, 3, 10);
            start = 13;
        }
        else if (data[0] == 0xE7)
        {
            layout = ZMudLayout.Old;
            kind = -1;
            special = Text.GetString(data, 1, 9);
            start = 10;
        }
        else throw new FormatException("Not a zMUD settings file (unknown first byte).");

        // The header between the special characters and the font holds preferences whose layout differs between files
        // (§3); the font record (Int32, ShortString name, UInt16 size, style byte) ends it.
        if (!FindFont(data, start, out var fontAt, out var fontName, out var fontSize))
            throw new FormatException("Not a zMUD settings file (no font record in the header).");

        var file = new ZMudSettingsFile
        {
            Layout = layout, FileKind = kind, SpecialCharacters = special, FontName = fontName, FontSize = fontSize,
        };
        var r = new Reader(data, fontAt + 4 + 1 + fontName.Length + 2 + 1);
        try
        {
            file.ReadLists(r);
        }
        catch (IndexOutOfRangeException)
        {
            throw new FormatException($"The zMUD settings file ends early (at byte {r.Position}).");
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new FormatException($"The zMUD settings file ends early (at byte {r.Position}).");
        }
        file.DecodedLength = r.Position;
        return file;
    }

    private static bool FindFont(ReadOnlySpan<byte> d, int start, out int at, out string name, out int size)
    {
        at = 0;
        name = "";
        size = 0;
        for (var p = start; p + 9 < d.Length && p < start + 160; p++)
        {
            // Int32 height: a small positive or negative number (the three high bytes all 00 or all FF).
            var hi = d.Slice(p + 1, 3);
            if (!(hi[0] == hi[1] && hi[1] == hi[2] && hi[0] is 0x00 or 0xFF)) continue;
            int n = d[p + 4];
            if (n is < 1 or > 31 || p + 5 + n + 3 > d.Length) continue;
            var ok = true;
            foreach (var c in d.Slice(p + 5, n))
                if (!(c == ' ' || c is >= (byte)'0' and <= (byte)'9' || c is >= (byte)'A' and <= (byte)'Z' || c is >= (byte)'a' and <= (byte)'z'))
                {
                    ok = false;
                    break;
                }
            if (!ok) continue;
            var s = d[p + 5 + n] | d[p + 6 + n] << 8;
            if (s is < 1 or > 200) continue;
            at = p;
            name = Text.GetString(d.Slice(p + 5, n));
            size = s;
            return true;
        }
        return false;
    }

    private void ReadLists(Reader r)
    {
        // 1. Classes: (01 record)* 00.
        while (r.Marker("class list"))
        {
            var name = r.Str();
            var b = r.Bytes(4);
            var comment = r.Str();
            var tail = r.Bytes(4);
            var parent = r.Str();
            Classes.Add(new ZMudClassRecord(name, b[0] != 0, b[1] != 0, b[2] != 0, comment, parent));
            Expect($"class \"{name}\"", b, "?? ?? ?? 00");
            Expect($"class \"{name}\"", tail, "00 00 00 00", 4);
        }

        // 2. Macros: (key:UInt16 record)* 0000.
        while (r.U16() is var key && key != 0)
        {
            var value = r.Str();
            var cls = r.Str();
            var b = r.Bytes(7);
            // zMUD's third macro option, Append, is one of the bytes that no sample sets (0, 3, 5 or 6).
            Macros.Add(new ZMudMacroRecord(key & 0xFF, key >> 8, value, cls, Send: b[1] != 0, DaisyChain: b[2] != 0, Enabled: b[4] != 0));
            Expect($"key {key:X4}", b, "00 ?? ?? 00 ?? 00 00");
        }

        // 3. Aliases.
        while (r.Marker("alias list"))
        {
            var name = r.Str();
            var value = r.Str();
            var cls = r.Str();
            var b = r.Bytes(2);
            var comment = r.Str();
            Aliases.Add(new ZMudAliasRecord(name, value, cls, b[1] != 0, comment));
            Expect($"alias \"{name}\"", b, "00 ??");
        }

        // 4. Variables.
        while (r.Marker("variable list"))
        {
            var name = r.Str();
            var value = r.Str();
            var def = r.Str();
            var cls = r.Str();
            var b = r.Bytes(5);
            Variables.Add(new ZMudVariableRecord(name, value, def, cls, UseDefault: b[0] != 0, Enabled: b[2] != 0));
            Expect($"variable \"{name}\"", b, "?? 00 ?? 00 00");
        }

        // 5. Paths.
        while (r.Marker("path list"))
        {
            var name = r.Str();
            var value = r.Str();
            var cls = r.Str();
            var b = r.Bytes(4);
            Paths.Add(new ZMudPathRecord(name, value, cls, b[1] != 0));
            Expect($"path \"{name}\"", b, "00 ?? 00 00");
        }

        // 6. Triggers: 29 fixed bytes (21 in the old layout).
        while (r.Marker("trigger list"))
        {
            var pattern = r.Str();
            var value = r.Str();
            var cls = r.Str();
            var b = r.Bytes(Layout == ZMudLayout.Old ? 21 : 29);
            var type = Layout == ZMudLayout.Old ? 0 : BitConverter.ToInt32(b, 19);
            Triggers.Add(new ZMudTriggerRecord(pattern, value, cls, Enabled: b[0] != 0, OnNewline: b[2] != 0, OnPrompt: b[6] != 0, type));
            // Byte 3 is set on the one alarm seen; bytes 11–14 are -1 (perhaps "no line colour").
            Expect($"trigger \"{pattern}\"", b, Layout == ZMudLayout.Old
                ? "?? 00 ?? ?? 00 00 ?? 00 00 00 00 ff ff ff ff 00 00 00 00 00 00"
                : "?? 00 ?? ?? 00 00 ?? 00 00 00 00 ff ff ff ff 00 00 00 00 ?? ?? ?? ?? 00 00 01 00 00 00");
        }

        // 7. Directions: (character record)* 00.
        while (r.U8() is var ch && ch != 0)
        {
            var rev = r.U8();
            var dir = r.U8();
            var value = r.Str();
            var cls = r.Str();
            var b = r.Bytes(4);
            Directions.Add(new ZMudDirectionRecord((char)ch, (char)rev, dir, value, cls, b[1] != 0));
            Expect($"direction {(char)ch}", b, "00 ?? 00 00");
        }

        // 8. A list that is empty in every sample (§5.8).
        if (r.U8() is var x && x != 0)
            throw new FormatException($"Unknown non-empty list at byte {r.Position - 1} (after the directions).");

        // 9. Buttons: (01 record)*, ended by 02 (§5.9).
        int marker;
        while ((marker = r.U8()) == 1)
        {
            var s = new string[6];
            for (var i = 0; i < 6; i++) s[i] = r.Str();
            var b = r.Bytes(22);
            var image = r.Str();
            var tail = r.Bytes(29);
            Buttons.Add(new ZMudButtonRecord(s[0], s[1], s[2], s[3], s[4], s[5],
                Width: b[0] | b[1] << 8, Height: b[2] | b[3] << 8, Toggle: b[16] != 0, Image: image));
        }
        if (marker != 2)
        {
            r.Position--;
            UnknownBytes.Add($"after the buttons: {marker:X2} where 02 was expected (byte {r.Position}); decoding stopped there");
            return;
        }

        // 10. The status line: 01 expression last-text, or 00.
        if (r.U8() == 1)
        {
            var expr = r.Str();
            var last = r.Str();
            Status = new ZMudStatusRecord(expr, last);
        }
        else r.Position--;
    }

    /// <summary>
    /// Notes the bytes of <paramref name="b"/> that differ from <paramref name="seen"/>: the values every sample has, as hex
    /// bytes, with <c>??</c> for the decoded ones. <paramref name="offset"/> numbers the bytes in the message.
    /// </summary>
    private void Expect(string what, byte[] b, string seen, int offset = 0)
    {
        var expected = seen.Split(' ');
        for (var i = 0; i < b.Length && i < expected.Length; i++)
        {
            if (expected[i] == "??" || Convert.ToByte(expected[i], 16) == b[i]) continue;
            UnknownBytes.Add($"{what}: byte {i + offset} is {b[i]:X2} (the samples have {expected[i]})");
        }
    }

    private sealed class Reader(byte[] data, int position)
    {
        public int Position { get; set; } = position;

        public int U8() => data[Position++];

        public int U16()
        {
            var v = data[Position] | data[Position + 1] << 8;
            Position += 2;
            return v;
        }

        public byte[] Bytes(int n)
        {
            if (Position + n > data.Length) throw new IndexOutOfRangeException();
            var b = data.AsSpan(Position, n).ToArray();
            Position += n;
            return b;
        }

        /// <summary>A string: UInt16 length, the characters and a NUL (the NUL is left out when the string is empty).</summary>
        public string Str()
        {
            var n = U16();
            if (n == 0) return "";
            if (Position + n + 1 > data.Length) throw new IndexOutOfRangeException();
            var s = Text.GetString(data, Position, n);
            Position += n;
            if (data[Position] != 0) throw new FormatException($"A string at byte {Position - n - 2} is not NUL-terminated.");
            Position++;
            return s;
        }

        /// <summary>The 01/00 "another record follows" byte of a list.</summary>
        public bool Marker(string list)
        {
            var b = U8();
            return b switch
            {
                1 => true,
                0 => false,
                _ => throw new FormatException($"Unexpected byte {b:X2} at {Position - 1} in the {list}."),
            };
        }
    }
}
