using System.Text;
using System.Text.RegularExpressions;
using AzMud.Client.Telnet;

namespace AzMud.Client.Net;

/// <summary>
/// A telnet proxy (cMUD's "Telnet Proxy"): a telnet server or shell on another computer that makes the MUD connection.
/// With <see cref="ProxySettings.User"/> set, the connector waits for a login prompt (<c>login:</c>, <c>username:</c>...)
/// and sends the user, then for a password prompt and sends <see cref="ProxySettings.Password"/> (if set). It then waits
/// until the proxy is ready (a shell-style prompt ending in <c>$ # &gt; %</c>, or no output for <see cref="QuietTime"/>)
/// and sends <see cref="ProxySettings.ConnectCommand"/> with <c>%host</c> and <c>%port</c> replaced (case-insensitive),
/// followed by CR LF.
/// </summary>
/// <remarks>
/// Telnet negotiation from the proxy during the login is refused (DONT for WILL, WONT for DO) so the login cannot stall
/// waiting for answers. Everything the proxy sends after the connect command belongs to the MUD session and is returned
/// by the first reads of the returned stream (nothing read past the handshake is lost). The proxy's own output before
/// that (banner, login prompts, shell prompt) is discarded.
/// </remarks>
public sealed partial class TelnetProxyConnector(ProxySettings settings) : IProxyConnector
{
    /// <summary>The connect command used when <see cref="ProxySettings.ConnectCommand"/> is empty.</summary>
    public const string DefaultConnectCommand = "telnet %host %port";

    private const int MaxText = 16 * 1024;

    public ProxySettings Settings { get; } = settings;

    /// <summary>
    /// After the login (or at once without one), how long the proxy may stay silent before the connect command is sent
    /// anyway when no shell-style prompt was recognised.
    /// </summary>
    public TimeSpan QuietTime { get; init; } = TimeSpan.FromMilliseconds(500);

    [GeneratedRegex(@"(login|user\s*name|username|user|account)\s*:\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LoginPrompt();

    [GeneratedRegex(@"pass(word|phrase)?\s*:\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PasswordPrompt();

    [GeneratedRegex(@"[$#>%]\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex ReadyPrompt();

    [GeneratedRegex(@"login incorrect|incorrect (password|login)|access denied|permission denied|authentication failed|invalid (password|login|user)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LoginFailed();

    [GeneratedRegex("%host", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HostVariable();

    [GeneratedRegex("%port", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PortVariable();

    /// <summary>The connect command for <paramref name="target"/>: <c>%host</c> and <c>%port</c> replaced (case-insensitive).</summary>
    public string ConnectCommandFor(TransportEndpoint target)
    {
        var command = string.IsNullOrWhiteSpace(Settings.ConnectCommand) ? DefaultConnectCommand : Settings.ConnectCommand;
        command = HostVariable().Replace(command, _ => target.Host);
        return PortVariable().Replace(command, _ => target.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public async Task<Stream> ConnectAsync(Stream proxyStream, TransportEndpoint target, CancellationToken cancellationToken)
    {
        var name = Settings.Describe();
        var reader = new ProxyReader(proxyStream, Settings);
        try
        {
            var loggedIn = false;
            if (!string.IsNullOrEmpty(Settings.User))
            {
                await reader.WaitForAsync(LoginPrompt(), "a login prompt", null, cancellationToken).ConfigureAwait(false);
                await SendLineAsync(proxyStream, Settings.User, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(Settings.Password))
                {
                    await reader.WaitForAsync(PasswordPrompt(), "a password prompt", LoginPrompt(), cancellationToken).ConfigureAwait(false);
                    await SendLineAsync(proxyStream, Settings.Password, cancellationToken).ConfigureAwait(false);
                }
                loggedIn = true;
            }

            // Wait until the proxy is ready for the command.
            while (true)
            {
                var text = reader.Text;
                if (LoginFailed().IsMatch(text)) throw new ProxyException($"{name} rejected the login.");
                var login = LoginPrompt().IsMatch(text);
                if (login || PasswordPrompt().IsMatch(text))
                {
                    // Only a prompt if nothing follows ("Last login:" can be the start of a longer line).
                    if (await reader.ReadAsync(QuietTime, cancellationToken).ConfigureAwait(false)) continue;
                    if (loggedIn) throw new ProxyException($"{name} rejected the login.");
                    throw new ProxyException(login
                        ? $"{name} asks for a login: set a user name."
                        : $"{name} asks for a password: none is set.");
                }
                if (ReadyPrompt().IsMatch(text)) break;
                if (!await reader.ReadAsync(QuietTime, cancellationToken).ConfigureAwait(false)) break; // quiet: go ahead
            }

            await SendLineAsync(proxyStream, ConnectCommandFor(target), cancellationToken).ConfigureAwait(false);
            return reader.DetachStream();
        }
        catch
        {
            reader.Abandon();
            throw;
        }
    }

    private static Task SendLineAsync(Stream stream, string text, CancellationToken cancellationToken) =>
        ProxyConnector.WriteAsync(stream, Encoding.UTF8.GetBytes(text + "\r\n"), cancellationToken);

    /// <summary>Reads the proxy's output as text, answering (refusing) telnet negotiation and dropping subnegotiations.</summary>
    private sealed class ProxyReader(Stream stream, ProxySettings settings)
    {
        private enum State : byte { Data, Iac, Verb, Sub, SubIac }

        private readonly byte[] _buffer = new byte[4096];
        private readonly StringBuilder _text = new();
        private Task<int>? _pending;
        private State _state;
        private byte _verb;

        /// <summary>The text received since the last recognised prompt.</summary>
        public string Text => _text.ToString();

        /// <summary>Reads until <paramref name="prompt"/> matches the text, then clears the text.</summary>
        public async Task WaitForAsync(Regex prompt, string what, Regex? rejected, CancellationToken cancellationToken)
        {
            while (true)
            {
                var text = _text.ToString();
                if (prompt.IsMatch(text))
                {
                    _text.Clear();
                    return;
                }
                if (LoginFailed().IsMatch(text) || rejected?.IsMatch(text) == true)
                    throw new ProxyException($"{settings.Describe()} rejected the login.");
                if (!await ReadAsync(null, cancellationToken).ConfigureAwait(false))
                    throw new ProxyException($"{settings.Describe()} did not send {what}.");
            }
        }

        /// <summary>
        /// Reads one chunk. With <paramref name="quiet"/>, returns false if nothing arrives in that time; the read stays
        /// pending, and whatever it receives is handed to the session by <see cref="DetachStream"/>.
        /// </summary>
        public async Task<bool> ReadAsync(TimeSpan? quiet, CancellationToken cancellationToken)
        {
            if (_pending is null)
            {
                _pending = stream.ReadAsync(_buffer, cancellationToken).AsTask();
                _ = _pending.ContinueWith(static t => _ = t.Exception, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
            if (quiet is { } q)
            {
                using var delayCancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                var delay = Task.Delay(q, delayCancel.Token);
                var first = await Task.WhenAny(_pending, delay).ConfigureAwait(false);
                if (first != _pending)
                {
                    await delay.ConfigureAwait(false); // throws if the connection attempt timed out or was cancelled
                    return false;
                }
                await delayCancel.CancelAsync().ConfigureAwait(false);
            }

            int n;
            try
            {
                n = await _pending.ConfigureAwait(false);
            }
            finally
            {
                _pending = null;
            }
            if (n <= 0) throw new ProxyException($"{settings.Describe()} closed the connection before it connected to the MUD.");
            await ParseAsync(n, cancellationToken).ConfigureAwait(false);
            return true;
        }

        private async Task ParseAsync(int count, CancellationToken cancellationToken)
        {
            List<byte>? replies = null;
            for (var i = 0; i < count; i++)
            {
                var b = _buffer[i];
                switch (_state)
                {
                    case State.Data:
                        if (b == TelnetCommand.IAC) _state = State.Iac;
                        else if (b != 0) _text.Append((char)b); // Latin-1
                        break;
                    case State.Iac:
                        _state = b switch
                        {
                            TelnetCommand.IAC => State.Data,
                            TelnetCommand.WILL or TelnetCommand.WONT or TelnetCommand.DO or TelnetCommand.DONT => State.Verb,
                            TelnetCommand.SB => State.Sub,
                            _ => State.Data, // GA, NOP...
                        };
                        if (b == TelnetCommand.IAC) _text.Append((char)b);
                        _verb = b;
                        break;
                    case State.Verb:
                        _state = State.Data;
                        // We agree to nothing: refuse what the proxy offers or asks for (answering a refusal is not needed).
                        if (_verb is TelnetCommand.WILL or TelnetCommand.DO)
                            (replies ??= []).AddRange([TelnetCommand.IAC, _verb == TelnetCommand.WILL ? TelnetCommand.DONT : TelnetCommand.WONT, b]);
                        break;
                    case State.Sub:
                        if (b == TelnetCommand.IAC) _state = State.SubIac;
                        break;
                    case State.SubIac:
                        _state = b == TelnetCommand.SE ? State.Data : State.Sub;
                        break;
                }
            }
            if (_text.Length > MaxText) _text.Remove(0, _text.Length - MaxText);
            if (replies is not null) await ProxyConnector.WriteAsync(stream, replies.ToArray(), cancellationToken).ConfigureAwait(false);
        }

        /// <summary>The stream for the session: the proxy stream, preceded by the result of a read still pending.</summary>
        public Stream DetachStream()
        {
            var pending = _pending;
            _pending = null;
            return pending is null ? stream : new PendingReadStream(stream, pending, _buffer);
        }

        /// <summary>The handshake failed: a pending read is left to fail when the connection is closed.</summary>
        public void Abandon() => _pending = null;
    }
}

/// <summary>A stream whose first read returns the result of a read that was already started on the inner stream.</summary>
internal sealed class PendingReadStream(Stream inner, Task<int> pending, byte[] buffer) : Stream
{
    private Task<int>? _pending = pending;
    private int _offset, _count;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override async ValueTask<int> ReadAsync(Memory<byte> destination, CancellationToken cancellationToken = default)
    {
        if (_pending is { } task)
        {
            _count = await task.WaitAsync(cancellationToken).ConfigureAwait(false);
            _offset = 0;
            _pending = null;
        }
        if (_count > 0)
        {
            var n = Math.Min(destination.Length, _count);
            buffer.AsMemory(_offset, n).CopyTo(destination);
            _offset += n;
            _count -= n;
            return n;
        }
        return await inner.ReadAsync(destination, cancellationToken).ConfigureAwait(false);
    }

    public override Task<int> ReadAsync(byte[] destination, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(destination.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] destination, int offset, int count) =>
        ReadAsync(destination.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> source, CancellationToken cancellationToken = default) =>
        inner.WriteAsync(source, cancellationToken);

    public override Task WriteAsync(byte[] source, int offset, int count, CancellationToken cancellationToken) =>
        inner.WriteAsync(source, offset, count, cancellationToken);

    public override void Write(byte[] source, int offset, int count) => inner.Write(source, offset, count);

    public override void Flush() => inner.Flush();

    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await inner.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }
}
