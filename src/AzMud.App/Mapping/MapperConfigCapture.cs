using AzMud.Core.Mapping;
using AzMud.Core.Text;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;

namespace AzMud.App.Mapping;

/// <summary>What the configuration wizard captured after its move: the lines, and how the capture ended.</summary>
/// <param name="Lines">The lines the MUD sent (the command's echo left out), the prompt last when one came.</param>
/// <param name="EndedByPrompt">A prompt ended the capture (else the time ran out).</param>
/// <param name="Error">Why nothing was sent, or null.</param>
public sealed record MapperCaptureResult(IReadOnlyList<ConfigLine> Lines, bool EndedByPrompt, string? Error = null);

/// <summary>
/// The configuration wizard's live capture (cMUD's Auto Configuration: "The movement command you entered will be sent to
/// the MUD and the text displayed by the MUD is captured"): sends one command and records what the MUD shows until the
/// prompt (a prompt ended by telnet GA or EOR, or a prompt-like line after the exit line), or until the time runs out.
/// It never sends anything else and never repeats the command.
/// </summary>
/// <remarks>
/// The command goes straight to the MUD (<see cref="AzMud.Client.ClientSession.Send"/>: no aliases, one line). The mapper
/// is told about the move only in Follow mode, so the map marker follows; in Map mode it is not, so no room is made
/// with a configuration that is being replaced.
/// </remarks>
public static class MapperConfigCapture
{
    public static async Task<MapperCaptureResult> CaptureAsync(SessionMapper mapper, string command, TimeSpan timeout,
        CancellationToken cancellation = default)
    {
        if (mapper.Client is not { IsConnected: true } client) return new MapperCaptureResult([], false, "Not connected.");
        var move = command.Replace("\r", "").Split('\n')[0].Trim();
        if (move.Length == 0) return new MapperCaptureResult([], false, "Enter the command that moves you, e.g. south.");

        var options = mapper.Settings.ToTextCaptureOptions();
        var prompts = new ParagraphRoomCapture(options);
        var lines = new List<ConfigLine>();
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var exitsSeen = false;

        void OnLine(object? sender, StyledLine line)
        {
            if (line.IsLocal || done.Task.IsCompleted) return;
            var captured = ConfigLine.From(line);
            lines.Add(captured);
            var isExit = options.ExitLine.IsMatch(captured.Text) || MapperConfigurator.LooksLikeExitLine(captured.Text, mapper.Map?.Directions);
            // A MUD without GA prompts: a prompt-like line after the exit line ends the room.
            if (exitsSeen && !isExit && !captured.IsBlank && prompts.IsPromptLine(captured.Text)) done.TrySetResult(true);
            exitsSeen |= isExit;
        }

        void OnPrompt(object? sender, StyledLine? prompt)
        {
            if (prompt is null || done.Task.IsCompleted || prompt.Text.Trim().Length == 0) return;
            lines.Add(ConfigLine.From(prompt, isPrompt: true));
            done.TrySetResult(true);
        }

        client.LineAdded += OnLine;
        client.PromptUpdated += OnPrompt;
        try
        {
            if (mapper.Mode == MapperMode.Follow) mapper.Map?.NotifyMove(move);
            client.Send(move);
            using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timer.CancelAfter(timeout);
            var ended = false;
            try
            {
                ended = await done.Task.WaitAsync(timer.Token);
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
            }
            return new MapperCaptureResult(lines.ToList(), ended);
        }
        finally
        {
            client.LineAdded -= OnLine;
            client.PromptUpdated -= OnPrompt;
        }
    }
}
