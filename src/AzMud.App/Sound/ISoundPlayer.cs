namespace AzMud.App.Sound;

/// <summary>
/// Plays sound files with the platform's audio facilities (see <see cref="SoundPlayers.CreateDefault"/>). The logic of
/// MSP/MXP sounds, music, priorities and repeats is in <see cref="SoundManager"/>; a player only plays one file once.
/// </summary>
public interface ISoundPlayer
{
    /// <summary>False when the platform has no way to play sounds (nothing is played, beeps are ignored).</summary>
    bool IsAvailable { get; }

    /// <summary>Starts playing <paramref name="path"/> once at <paramref name="volume"/> (0-100). Null if it cannot be played.</summary>
    ISoundPlayback? Play(string path, int volume);

    /// <summary>The system beep (#BEEP, the telnet bell).</summary>
    void Beep();

    /// <summary>
    /// #BEEP value: the Windows event sound <paramref name="sound"/> (<c>MessageBeep</c>'s type: 16 the critical stop,
    /// 32 the question, 48 the exclamation, 64 the asterisk). Platforms without them beep.
    /// </summary>
    void Beep(int sound) => Beep();
}

/// <summary>One file being played.</summary>
public interface ISoundPlayback : IDisposable
{
    /// <summary>Completes when the file has finished playing or was stopped.</summary>
    Task Completion { get; }

    /// <summary>Stops playing (completes <see cref="Completion"/>).</summary>
    void Stop();

    /// <summary>Pauses playback (#MEDIA pause), where the platform can.</summary>
    void Pause() { }

    /// <summary>Resumes a paused playback (#MEDIA resume/play).</summary>
    void Resume() { }
}

/// <summary>A player that plays nothing (no audio support found).</summary>
public sealed class NullSoundPlayer : ISoundPlayer
{
    public static NullSoundPlayer Instance { get; } = new();

    public bool IsAvailable => false;

    public ISoundPlayback? Play(string path, int volume) => null;

    public void Beep() { }
}

/// <summary>The default player of the platform.</summary>
public static class SoundPlayers
{
    /// <summary>
    /// macOS: <c>afplay</c> (every format Core Audio reads) and <c>NSBeep</c>. Windows: MCI (<c>winmm</c>: WAV, MP3, MIDI)
    /// and <c>MessageBeep</c>. Linux: <c>ffplay</c>, <c>paplay</c>, <c>pw-play</c> or <c>aplay</c>, whichever is installed.
    /// Otherwise a <see cref="NullSoundPlayer"/>.
    /// </summary>
    public static ISoundPlayer CreateDefault()
    {
        if (OperatingSystem.IsMacOS()) return new MacSoundPlayer();
        if (OperatingSystem.IsWindows()) return new WindowsSoundPlayer();
        if (OperatingSystem.IsLinux()) return LinuxSoundPlayer.TryCreate() ?? (ISoundPlayer)NullSoundPlayer.Instance;
        return NullSoundPlayer.Instance;
    }
}
