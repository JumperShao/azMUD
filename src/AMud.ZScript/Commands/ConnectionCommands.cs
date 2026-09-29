using AMud.Core.Model;
using AMud.ZScript.Runtime;

namespace AMud.ZScript.Commands;

/// <summary>Connection, login and protocol commands.</summary>
internal static partial class CommandRegistrations
{
    private static void RegisterConnection()
    {
        Reg("CONNECT", c =>
        {
            if (c.Host.IsConnected) c.Host.Disconnect();
            c.Host.Connect(c.Profile.Host, c.Profile.Port);
            return Flow.Normal;
        });
        Reg("DISCONNECT", c =>
        {
            c.Host.Disconnect();
            return Flow.Normal;
        });
        CommandTable.AddAlias("ZAP", "DISCONNECT");
        Reg("SESSION", c =>
        {
            if (c.HasValue(1))
            {
                if (c.Host.IsConnected) c.Host.Disconnect();
                c.Host.Connect(c.Text(0), c.Expr(1).AsInt32());
            }
            else c.Warn("opening another session is not supported; give a host and port to reconnect this one");
            return Flow.Normal;
        }, "connects the current session to a host and port; new windows are not opened");
        Reg("CHARACTER", c =>
        {
            c.Engine.SendCommand(c.Profile.Character ?? "", c.Frame);
            return Flow.Normal;
        });
        Reg("PW", c =>
        {
            // Not echoed: send raw with the line ending.
            c.Host.SendRaw((c.Profile.Password ?? "") + "\r\n");
            return Flow.Normal;
        });
        Reg("HOST", c =>
        {
            c.Engine.SendCommand(c.Profile.Host, c.Frame);
            return Flow.Normal;
        });
        Reg("SENDGMCP", SendGmcp);
        Reg("GMCP", SendGmcp);
        CommandTable.Get("GMCP").Status = ImplementationStatus.Implemented;
        Unsupported("SENDSB", "IClientHost has no telnet subnegotiation API");
        Unsupported("PUEBLO", "Pueblo is not supported");
    }

    private static Flow SendGmcp(CommandContext c)
    {
        var package = c.Text(0).Trim();
        if (package.Length == 0) return Flow.Normal;
        string? json = null;
        if (c.HasValue(1))
        {
            var data = c.TextValue(1);
            var s = data.AsString().Trim();
            if (data.Kind is ZValueKind.List or ZValueKind.Record || data.LooksLikeRecord || data.LooksLikeList && c.Args[1].Form == Syntax.ArgForm.Brace)
                json = ZFormat.ToJson(data);
            else if (s.Length > 0 && s[0] is '{' or '[' or '"' && ZFormat.TryParseJson(s, out _)) json = s;
            else if (ZFormat.TryParseJson(s, out var parsed) && parsed.Kind is ZValueKind.Integer or ZValueKind.Float) json = s;
            else json = System.Text.Json.JsonSerializer.Serialize(s);
        }
        c.Host.SendGmcp(package, json);
        return Flow.Normal;
    }
}
