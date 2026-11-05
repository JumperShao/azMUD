using System.Text;
using AzMud.Core.Model;
using AzMud.Import.Cmud;
using AzMud.Import.Native;
using AzMud.Import.Package;
using AzMud.Import.Session;
using AzMud.Import.Text;
using AzMud.Import.Xml;
using AzMud.Import.ZMud;

namespace AzMud.Import;

/// <summary>
/// Single entry point for importing settings. Detects the format from the file header, content and extension:
/// cMUD <c>.pkg</c> (SQLite 3), legacy SQLite 2 packages (rejected with <see cref="UnsupportedLegacyPackageException"/>),
/// cMUD XML, zMUD/cMUD text scripts, zMUD binary <c>.MUD</c> settings files, azMUD native JSON, cMUD mapper <c>.ini</c> files,
/// and whole cMUD session folders.
/// </summary>
public static class SettingsImporter
{
    /// <summary>Imports a file or a cMUD session directory.</summary>
    /// <exception cref="UnsupportedLegacyPackageException">An SQLite 2 package from cMUD 1.x/2.x.</exception>
    /// <exception cref="UnsupportedFormatException">The format is not recognised or not importable.</exception>
    /// <exception cref="SettingsImportException">The file is recognised but damaged.</exception>
    public static SettingsImportResult Import(string path, CmudImportOptions? packageOptions = null)
    {
        var format = DetectFormat(path);
        return format switch
        {
            SettingsFormat.CmudSessionFolder => CmudSessionImporter.ImportFolder(path, packageOptions),
            SettingsFormat.CmudPackage => CmudPackageReader.Read(path, packageOptions),
            SettingsFormat.LegacyCmudPackage => throw LegacyError(path),
            SettingsFormat.CmudXml => CmudXmlReader.ReadFile(path),
            SettingsFormat.ZScriptText => ZScriptTextReader.ReadFile(path, packageOptions?.ZMudSource == true),
            SettingsFormat.NativeJson => ImportNative(path),
            SettingsFormat.CmudIni => ImportIni(path),
            SettingsFormat.ZMudSettings => ZMudSettingsReader.ReadFile(path),
            _ => throw new UnsupportedFormatException(Directory.Exists(path)
                ? $"{path} is not a cMUD session folder (no .pkg file)."
                : $"{Path.GetFileName(path)}: unrecognised settings format.", path),
        };
    }

    /// <summary>Detects the format of a file or directory without importing it.</summary>
    public static SettingsFormat DetectFormat(string path)
    {
        if (Directory.Exists(path))
            return CmudSessionImporter.IsSessionFolder(path) ? SettingsFormat.CmudSessionFolder : SettingsFormat.Unknown;
        if (!File.Exists(path)) throw new SettingsImportException($"File not found: {path}", path);

        switch (SqliteFiles.Detect(path, out _))
        {
            case SqliteFiles.Kind.Sqlite3: return SettingsFormat.CmudPackage;
            case SqliteFiles.Kind.Sqlite2: return SettingsFormat.LegacyCmudPackage;
        }

        var ext = Path.GetExtension(path).ToLowerInvariant();
        var head = ReadHead(path, 64 * 1024, out var binary, out var bytes);
        if (binary)
        {
            if (ZMudSettingsFile.LooksLikeMud(bytes)) return SettingsFormat.ZMudSettings;
            if (ext == ".mud")
                throw new UnsupportedFormatException(
                    $"{Path.GetFileName(path)} is not a zMUD settings file azMUD can read (its header is not one of the known layouts); open it in cMUD, which converts it to a .pkg, and import that.", path);
            return SettingsFormat.Unknown;
        }
        if (ext == ".ini") return SettingsFormat.CmudIni;
        if (NativeProfileSerializer.LooksLikeNative(head)) return SettingsFormat.NativeJson;
        if (CmudXmlReader.LooksLikeCmudXml(head)) return SettingsFormat.CmudXml;
        if (ZScriptTextReader.LooksLikeScript(head)) return SettingsFormat.ZScriptText;
        return ext switch
        {
            ".xml" => SettingsFormat.CmudXml,
            ".json" => SettingsFormat.NativeJson,
            ".txt" or ".zsc" or ".cmd" or ".set" or ".zmud" or ".cmud" => SettingsFormat.ZScriptText,
            _ => SettingsFormat.Unknown,
        };
    }

    private static UnsupportedLegacyPackageException LegacyError(string path)
    {
        SqliteFiles.Detect(path, out var header);
        return new UnsupportedLegacyPackageException(path, header);
    }

    private static string ReadHead(string path, int max, out bool binary, out byte[] bytes)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var buf = new byte[Math.Min(max, Math.Max(0, (int)Math.Min(fs.Length, max)))];
        var n = fs.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
        binary = buf.AsSpan(0, n).IndexOf((byte)0) >= 0;
        bytes = n == buf.Length ? buf : buf[..n];
        return Encoding.UTF8.GetString(buf, 0, n);
    }

    private static SettingsImportResult ImportNative(string path)
    {
        var profile = NativeProfileSerializer.Deserialize(File.ReadAllText(path));
        return new SettingsImportResult(SettingsFormat.NativeJson, path, profile, profile.GetCmudData(), new List<ImportWarning>());
    }

    private static SettingsImportResult ImportIni(string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        var w = new ImportWarningList();
        if (dir is not null && CmudSessionImporter.IsSessionFolder(dir))
            w.Info(ImportWarningCodes.Skipped, $"{Path.GetFileName(path)} is part of a session folder; import the folder to get the settings too.");
        var profile = new Profile { Name = Path.GetFileNameWithoutExtension(path) };
        foreach (var (section, key, value) in IniFile.Load(path).All())
            profile.Options[$"{CmudSessionImporter.SessionIniPrefix}{section}.{key}"] = value;
        return new SettingsImportResult(SettingsFormat.CmudIni, path, profile, new CmudProfileData(), w);
    }
}
