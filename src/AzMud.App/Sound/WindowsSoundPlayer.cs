using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace AzMud.App.Sound;

/// <summary>
/// Windows: the Media Control Interface of <c>winmm.dll</c> (<c>mciSendString</c>), which plays WAV, MP3 and MIDI files
/// several at a time, each under its own alias; the end of a file is detected by polling its mode. <c>MessageBeep</c>
/// for the beep.
/// </summary>
public sealed class WindowsSoundPlayer : ISoundPlayer
{
    private static int _next;

    public bool IsAvailable => OperatingSystem.IsWindows();

    public ISoundPlayback? Play(string path, int volume)
    {
        if (!IsAvailable || !File.Exists(path)) return null;
        var alias = "azmud" + Interlocked.Increment(ref _next).ToString(CultureInfo.InvariantCulture);
        var type = Path.GetExtension(path).ToLowerInvariant() is ".mid" or ".midi" or ".rmi" ? "sequencer" : "mpegvideo";
        if (Send($"open \"{path.Replace("\"", "")}\" type {type} alias {alias}") != 0) return null;
        if (type == "mpegvideo") Send($"setaudio {alias} volume to {Math.Clamp(volume, 0, 100) * 10}");
        if (Send($"play {alias}") != 0)
        {
            Send($"close {alias}");
            return null;
        }
        return new MciPlayback(alias);
    }

    public void Beep() => Beep(0);

    /// <summary>#BEEP value: <c>MessageBeep</c> with that type (0 the default sound), as cMUD plays "the corresponding windows event".</summary>
    public void Beep(int sound)
    {
        if (!IsAvailable) return;
        try { MessageBeep(unchecked((uint)sound)); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    }

    internal static int Send(string command) => Send(command, out _);

    internal static int Send(string command, out string result)
    {
        result = "";
        if (!OperatingSystem.IsWindows()) return -1;
        try
        {
            var buffer = new StringBuilder(128);
            var error = mciSendStringW(command, buffer, buffer.Capacity, IntPtr.Zero);
            result = buffer.ToString();
            return error;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return -1;
        }
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendStringW(string command, StringBuilder? returnValue, int returnLength, IntPtr callback);

    [DllImport("user32.dll")]
    private static extern bool MessageBeep(uint type);

    private sealed class MciPlayback : ISoundPlayback
    {
        private readonly string _alias;
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly CancellationTokenSource _poll = new();
        private int _closed;

        public MciPlayback(string alias)
        {
            _alias = alias;
            _ = PollAsync();
        }

        public Task Completion => _done.Task;

        private async Task PollAsync()
        {
            try
            {
                while (!_poll.IsCancellationRequested)
                {
                    await Task.Delay(200, _poll.Token);
                    if (Send($"status {_alias} mode", out var mode) != 0 || mode.StartsWith("stopped", StringComparison.OrdinalIgnoreCase)) break;
                }
            }
            catch (TaskCanceledException) { }
            Close();
        }

        private void Close()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            Send($"close {_alias}");
            _done.TrySetResult();
        }

        public void Stop()
        {
            _poll.Cancel();
            Send($"stop {_alias}");
            Close();
        }

        public void Pause() => Send($"pause {_alias}");

        public void Resume() => Send($"resume {_alias}");

        public void Dispose() => Stop();
    }
}
