using System.Runtime.InteropServices;
using AzMud.App.Services;
using WeCantSpell.Hunspell;

namespace AzMud.App.Spelling;

/// <summary>
/// Checks the spelling of words (cMUD's spell checking of the command line and the editor). On macOS the system's
/// spell checker (<c>NSSpellChecker</c>: the user's languages and learned words); elsewhere Hunspell with the bundled
/// en_US dictionary (SCOWL, see <c>Dictionaries/LICENSE-en_US.txt</c>) and a personal word list in the data folder.
/// Implementations are safe to call from the UI thread only.
/// </summary>
public interface ISpellChecker
{
    /// <summary>Where the checking comes from (for the Preferences help).</summary>
    string Name { get; }

    /// <summary>True when <paramref name="word"/> is spelled correctly (or learned, or ignored).</summary>
    bool Check(string word);

    /// <summary>Suggestions for a misspelled word, best first (at most a handful).</summary>
    IReadOnlyList<string> Suggest(string word);

    /// <summary>Adds a word to the user's dictionary (it is never marked again).</summary>
    void Learn(string word);

    /// <summary>Ignores a word until azMUD quits.</summary>
    void Ignore(string word);
}

/// <summary>The spell checkers: the platform's, created once.</summary>
public static class SpellCheckers
{
    private static ISpellChecker? _default;

    /// <summary>The platform's checker: macOS's system checker, else Hunspell (en_US); tests may replace it.</summary>
    public static ISpellChecker Default
    {
        get => _default ??= Create();
        set => _default = value;
    }

    private static ISpellChecker Create()
    {
        if (PlatformInfo.IsMacOS && MacSpellChecker.TryCreate() is { } mac) return mac;
        return HunspellSpellChecker.CreateDefault(Path.Combine(AppPaths.Home, "dictionary.txt"));
    }
}

/// <summary>Hunspell (WeCantSpell.Hunspell) with the bundled en_US dictionary and a personal word list.</summary>
public sealed class HunspellSpellChecker : ISpellChecker
{
    private readonly WordList _words;
    private readonly HashSet<string> _personal = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);
    private readonly string? _personalFile;

    public HunspellSpellChecker(WordList words, string? personalFile = null)
    {
        _words = words;
        _personalFile = personalFile;
        try
        {
            if (personalFile is not null && File.Exists(personalFile))
                foreach (var w in File.ReadAllLines(personalFile)) if (w.Trim().Length > 0) _personal.Add(w.Trim());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public string Name => "Hunspell (English, United States)";

    /// <summary>The bundled en_US dictionary (embedded in the app).</summary>
    public static HunspellSpellChecker CreateDefault(string? personalFile = null)
    {
        var assembly = typeof(HunspellSpellChecker).Assembly;
        using var dic = assembly.GetManifestResourceStream("Spelling.en_US.dic") ?? throw new InvalidOperationException("The en_US dictionary is missing.");
        using var aff = assembly.GetManifestResourceStream("Spelling.en_US.aff") ?? throw new InvalidOperationException("The en_US affix file is missing.");
        return new HunspellSpellChecker(WordList.CreateFromStreams(dic, aff), personalFile);
    }

    public bool Check(string word) => _personal.Contains(word) || _ignored.Contains(word) || _words.Check(word);

    public IReadOnlyList<string> Suggest(string word) => _words.Suggest(word, SuggestOptions).Take(8).ToList();

    /// <summary>
    /// The suggestion search's time budget. The library's default is short enough that a busy machine (a script running,
    /// the output flooding) cuts the search off before the best suggestion: "helo" gave only "hole". A suggestion is asked
    /// for on a right-click, so a second at most is fine.
    /// </summary>
    private static readonly QueryOptions SuggestOptions = new()
    {
        TimeLimitSuggestGlobal = TimeSpan.FromSeconds(1),
        TimeLimitSuggestStep = TimeSpan.FromMilliseconds(500),
    };

    public void Learn(string word)
    {
        if (!_personal.Add(word) || _personalFile is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_personalFile)!);
            File.AppendAllLines(_personalFile, [word]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Ignore(string word) => _ignored.Add(word);
}

/// <summary>
/// macOS's system spell checker (<c>NSSpellChecker.sharedSpellChecker</c>) through the Objective-C runtime: the user's
/// languages, and the words they taught the system (Learn adds to the same list as other apps).
/// </summary>
public sealed class MacSpellChecker : ISpellChecker
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";

    private readonly IntPtr _checker;
    private readonly HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);

    private MacSpellChecker(IntPtr checker) => _checker = checker;

    public string Name => "the macOS spell checker";

    [StructLayout(LayoutKind.Sequential)]
    private struct NSRange
    {
        public nint Location;
        public nint Length;
    }

    [DllImport(ObjC, EntryPoint = "objc_getClass")]
    private static extern IntPtr GetClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjC, EntryPoint = "sel_registerName")]
    private static extern IntPtr Selector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern NSRange SendRange(IntPtr receiver, IntPtr selector, IntPtr text, nint start);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendGuesses(IntPtr receiver, IntPtr selector, NSRange range, IntPtr text, IntPtr language, nint tag);

    [DllImport(ObjC, EntryPoint = "objc_autoreleasePoolPush")]
    private static extern IntPtr PoolPush();

    [DllImport(ObjC, EntryPoint = "objc_autoreleasePoolPop")]
    private static extern void PoolPop(IntPtr pool);

    [DllImport(CoreFoundation, EntryPoint = "CFStringCreateWithCharacters", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateString(IntPtr allocator, string chars, nint length);

    [DllImport(CoreFoundation, EntryPoint = "CFRelease")]
    private static extern void Release(IntPtr cf);

    /// <summary>The system checker, or null when AppKit cannot be loaded (not macOS, a stripped-down system).</summary>
    public static MacSpellChecker? TryCreate()
    {
        try
        {
            if (!NativeLibrary.TryLoad(AppKit, out _)) return null;
            var cls = GetClass("NSSpellChecker");
            if (cls == IntPtr.Zero) return null;
            var checker = Send(cls, Selector("sharedSpellChecker"));
            return checker == IntPtr.Zero ? null : new MacSpellChecker(checker);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return null;
        }
    }

    private static IntPtr NewString(string s) => CreateString(IntPtr.Zero, s, s.Length);

    public bool Check(string word)
    {
        if (word.Length == 0 || _ignored.Contains(word)) return true;
        var pool = PoolPush();
        var text = NewString(word);
        try
        {
            var range = SendRange(_checker, Selector("checkSpellingOfString:startingAt:"), text, 0);
            return range.Length == 0; // NSNotFound and no length: nothing misspelled
        }
        finally
        {
            Release(text);
            PoolPop(pool);
        }
    }

    public IReadOnlyList<string> Suggest(string word)
    {
        var result = new List<string>();
        var pool = PoolPush();
        var text = NewString(word);
        try
        {
            var array = SendGuesses(_checker, Selector("guessesForWordRange:inString:language:inSpellDocumentWithTag:"),
                new NSRange { Location = 0, Length = word.Length }, text, IntPtr.Zero, 0);
            if (array == IntPtr.Zero) return result;
            var count = (long)Send(array, Selector("count"));
            for (nint i = 0; i < Math.Min(count, 8); i++)
            {
                var item = Send(array, Selector("objectAtIndex:"), (IntPtr)i);
                var utf8 = Send(item, Selector("UTF8String"));
                if (Marshal.PtrToStringUTF8(utf8) is { Length: > 0 } s) result.Add(s);
            }
            return result;
        }
        finally
        {
            Release(text);
            PoolPop(pool);
        }
    }

    public void Learn(string word)
    {
        var pool = PoolPush();
        var text = NewString(word);
        try { Send(_checker, Selector("learnWord:"), text); }
        finally
        {
            Release(text);
            PoolPop(pool);
        }
    }

    public void Ignore(string word) => _ignored.Add(word);
}
