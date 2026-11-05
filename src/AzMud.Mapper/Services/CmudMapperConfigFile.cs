using System.Buffers.Binary;

namespace AzMud.Mapper.Services;

/// <summary>
/// cMUD's binary mapper configuration file (<c>*.zfg</c>: the Map Preferences › Configuration pages, room name,
/// description, exits and prompt). The layout is reconstructed from two samples (docs/formats/cmud-other-files.md §1) and
/// is only partly understood:
/// <code>
/// offset size
///  0     1    format version: 211 (0xD3, 2009, 61 bytes, all zero) or 214 (0xD6, 2021, 87 bytes)
///  1     7×4  int32 LE: 0, then paragraph and start-line numbers (2021: -1 -1 0 / 0 1 0, INFERRED
///             name/description/exits paragraph, then name/description/exits line)
///  29    10   flag bytes (0/1; the Room Name/Description/Exits check boxes, UNVERIFIED order)
///  39    2+n  the exit line keyword: uint16 LE length + n cp1252 characters ("exit")
///  41+n  13   flag bytes and a prompt character (2021: 00 01 00 00 00 00 02 73 00 00 00 00 01, UNVERIFIED)
///  54+n  2+m  the prompt trigger pattern: uint16 LE length + m characters
///  56+n+m 1   0
///  57+n+m 1   PERL regular expression (1 = the pattern is a regex; INFERRED)
///  58+n+m 6   0
/// </code>
/// Version 211 files are three bytes shorter in an unknown place; the only sample is all zero (no configuration).
/// </summary>
public sealed class CmudMapperConfigFile
{
    /// <summary>The version byte of the 2021 (cMUD 3.34) sample, whose layout is decoded.</summary>
    public const int Version214 = 214;

    private CmudMapperConfigFile() { }

    /// <summary>The first byte (211 or 214 in the samples).</summary>
    public int Version { get; private init; }

    /// <summary>True when the file carries no configuration (every byte after the version is zero).</summary>
    public bool IsBlank { get; private init; }

    /// <summary>True when the version-214 layout was decoded; false for a blank or an unknown layout.</summary>
    public bool IsDecoded { get; private init; }

    /// <summary>The seven int32 values after the version byte (decoded files only).</summary>
    public IReadOnlyList<int> Numbers { get; private init; } = [];

    /// <summary>The exit line keyword (Room Exits › Exit line keyword), empty when none or not decoded.</summary>
    public string ExitKeyword { get; private init; } = "";

    /// <summary>The prompt trigger pattern (MUD Prompt › Prompt trigger pattern), empty when none or not decoded.</summary>
    public string PromptPattern { get; private init; } = "";

    /// <summary>MUD Prompt › PERL Regular Expression: the prompt pattern is a regex rather than a zScript pattern.</summary>
    public bool PromptIsRegex { get; private init; }

    /// <summary>True when <paramref name="data"/> looks like a binary cMUD configuration (not azMUD's text export).</summary>
    public static bool IsBinary(ReadOnlySpan<byte> data) => data.IndexOf((byte)0) >= 0;

    /// <summary>Reads a binary <c>.zfg</c>; null when it is empty or too damaged to hold even the version byte.</summary>
    public static CmudMapperConfigFile? Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return null;
        var version = data[0];
        if (!data[1..].ContainsAnyExcept((byte)0)) return new CmudMapperConfigFile { Version = version, IsBlank = true };
        if (version == Version214 && TryDecode214(data, out var decoded)) return decoded;
        return new CmudMapperConfigFile { Version = version };
    }

    /// <summary>Reads a <c>.zfg</c> file; null when it cannot be read or parsed.</summary>
    public static CmudMapperConfigFile? Load(string path)
    {
        try
        {
            return Parse(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool TryDecode214(ReadOnlySpan<byte> data, out CmudMapperConfigFile result)
    {
        result = null!;
        const int numbersAt = 1, flagsAt = numbersAt + 7 * 4, keywordAt = flagsAt + 10;
        if (data.Length < keywordAt + 2) return false;
        var numbers = new int[7];
        for (var i = 0; i < numbers.Length; i++) numbers[i] = BinaryPrimitives.ReadInt32LittleEndian(data[(numbersAt + 4 * i)..]);
        if (!TryString(data, keywordAt, out var keyword, out var next)) return false;
        var patternAt = next + 13;
        if (!TryString(data, patternAt, out var pattern, out next)) return false;
        if (next + 8 != data.Length) return false; // the tail: 0, the PERL flag, six zeros
        result = new CmudMapperConfigFile
        {
            Version = data[0], IsDecoded = true, Numbers = numbers, ExitKeyword = keyword, PromptPattern = pattern,
            PromptIsRegex = data[next + 1] != 0,
        };
        return true;
    }

    private static bool TryString(ReadOnlySpan<byte> data, int at, out string value, out int next)
    {
        value = "";
        next = at;
        if (at + 2 > data.Length) return false;
        var length = BinaryPrimitives.ReadUInt16LittleEndian(data[at..]);
        if (at + 2 + length > data.Length) return false;
        var bytes = data.Slice(at + 2, length);
        if (bytes.IndexOf((byte)0) >= 0) return false;
        value = Storage.MapText.Decode(bytes); // UTF-8 when valid, else Windows-1252, as in the map
        next = at + 2 + length;
        return true;
    }
}
