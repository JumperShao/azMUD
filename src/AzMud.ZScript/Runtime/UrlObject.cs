using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Runtime;

/// <summary>
/// The URL object of <c>%url</c> (CMUDPro): the parts of a URL, its query and POST parameters, synchronous HTTP
/// GET/POST/HEAD requests, <c>Browse</c> and <c>Download</c> (into the data directory). Requests use
/// <see cref="ZScriptOptions.HttpHandler"/> when set (tests), with <see cref="ZScriptOptions.HttpTimeout"/>.
/// </summary>
internal sealed class UrlObject : ScriptObject
{
    private readonly ZScriptEngine _engine;
    private ZRecord _params = new();
    private ZRecord _postParams = new();
    private HttpResponseMessage? _response;

    public UrlObject(ZScriptEngine engine, string url)
    {
        _engine = engine;
        Url = url;
    }

    public override string TypeName => "URL";

    public string Protocol { get; set; } = "http";
    public string Host { get; set; } = "";
    public string Port { get; set; } = "";
    public string Path { get; set; } = "/";
    public string Filename { get; set; } = "";
    public string Anchor { get; set; } = "";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string ProxyHost { get; set; } = "";
    public string ProxyPort { get; set; } = "";
    public string ProxyUsername { get; set; } = "";
    public string ProxyPassword { get; set; } = "";

    /// <summary>The full URL, built from its parts; setting it splits it into the parts.</summary>
    public string Url
    {
        get
        {
            var sb = new StringBuilder();
            sb.Append(Protocol.Length > 0 ? Protocol : "http").Append("://");
            if (Username.Length > 0)
            {
                sb.Append(Uri.EscapeDataString(Username));
                if (Password.Length > 0) sb.Append(':').Append(Uri.EscapeDataString(Password));
                sb.Append('@');
            }
            sb.Append(Host);
            if (Port.Length > 0) sb.Append(':').Append(Port);
            var path = Path.Length == 0 ? "/" : Path;
            if (!path.StartsWith('/')) path = "/" + path;
            if (!path.EndsWith('/')) path += "/";
            sb.Append(path).Append(Filename);
            if (_params.Count > 0) sb.Append('?').Append(Encode(_params));
            if (Anchor.Length > 0) sb.Append('#').Append(Anchor);
            return sb.ToString();
        }
        set => Parse(value);
    }

    private void Parse(string url)
    {
        url = url.Trim();
        if (!url.Contains("://", StringComparison.Ordinal)) url = "http://" + url;
        var scheme = url.IndexOf("://", StringComparison.Ordinal);
        Protocol = url[..scheme];
        var rest = url[(scheme + 3)..];
        var hash = rest.IndexOf('#');
        Anchor = hash >= 0 ? rest[(hash + 1)..] : "";
        if (hash >= 0) rest = rest[..hash];
        var query = rest.IndexOf('?');
        _params = query >= 0 ? Decode(rest[(query + 1)..]) : new ZRecord();
        if (query >= 0) rest = rest[..query];
        var slash = rest.IndexOf('/');
        var authority = slash >= 0 ? rest[..slash] : rest;
        var path = slash >= 0 ? rest[slash..] : "/";
        var at = authority.LastIndexOf('@');
        Username = Password = "";
        if (at >= 0)
        {
            var user = authority[..at];
            var colon = user.IndexOf(':');
            Username = Uri.UnescapeDataString(colon >= 0 ? user[..colon] : user);
            Password = colon >= 0 ? Uri.UnescapeDataString(user[(colon + 1)..]) : "";
            authority = authority[(at + 1)..];
        }
        var portSep = authority.LastIndexOf(':');
        if (portSep >= 0 && authority[(portSep + 1)..].All(char.IsAsciiDigit) && !authority.EndsWith(']'))
        {
            Host = authority[..portSep];
            Port = authority[(portSep + 1)..];
        }
        else
        {
            Host = authority;
            Port = "";
        }
        var lastSlash = path.LastIndexOf('/');
        Path = path[..(lastSlash + 1)];
        Filename = path[(lastSlash + 1)..];
    }

    internal static string Encode(ZRecord values) =>
        string.Join('&', values.Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value.AsString())));

    internal static ZRecord Decode(string text)
    {
        var rec = new ZRecord();
        foreach (var pair in text.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            var key = Unescape(eq >= 0 ? pair[..eq] : pair);
            rec[key] = Unescape(eq >= 0 ? pair[(eq + 1)..] : "");
        }
        return rec;
    }

    private static string Unescape(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));

    // ------------------------------------------------------------------ requests

    private HttpClient CreateClient()
    {
        HttpMessageHandler handler;
        if (_engine.Options.HttpHandler is { } injected) handler = injected;
        else
        {
            var sockets = new SocketsHttpHandler();
            if (ProxyHost.Length > 0)
            {
                var proxy = new WebProxy(ProxyHost, int.TryParse(ProxyPort, out var p) ? p : 8080);
                if (ProxyUsername.Length > 0) proxy.Credentials = new NetworkCredential(ProxyUsername, ProxyPassword);
                sockets.Proxy = proxy;
                sockets.UseProxy = true;
            }
            handler = sockets;
        }
        return new HttpClient(handler, disposeHandler: _engine.Options.HttpHandler is null) { Timeout = _engine.Options.HttpTimeout };
    }

    private HttpResponseMessage? Send(HttpMethod method, bool post)
    {
        var request = new HttpRequestMessage(method, Url);
        if (Username.Length > 0)
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(Username + ":" + Password)));
        if (post) request.Content = new StringContent(Encode(_postParams), Encoding.UTF8, "application/x-www-form-urlencoded");
        using var client = CreateClient();
        try
        {
            HttpResponseMessage response;
            try
            {
                response = client.Send(request, HttpCompletionOption.ResponseContentRead);
            }
            catch (NotSupportedException)
            {
                // A handler that only implements SendAsync.
                var retry = new HttpRequestMessage(method, request.RequestUri);
                foreach (var h in request.Headers) retry.Headers.TryAddWithoutValidation(h.Key, h.Value);
                if (post) retry.Content = new StringContent(Encode(_postParams), Encoding.UTF8, "application/x-www-form-urlencoded");
                response = Task.Run(() => client.SendAsync(retry)).GetAwaiter().GetResult();
            }
            _response?.Dispose();
            _response = response;
            return response;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or UriFormatException)
        {
            _response?.Dispose();
            _response = null;
            _engine.ReportError($"%url: {method} {Url} failed: {ex.Message}");
            return null;
        }
    }

    private static byte[] ReadBytes(HttpResponseMessage response)
    {
        using var stream = response.Content.ReadAsStream();
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    private static string ReadText(HttpResponseMessage response)
    {
        var bytes = ReadBytes(response);
        var charset = response.Content.Headers.ContentType?.CharSet;
        Encoding encoding;
        try
        {
            encoding = string.IsNullOrEmpty(charset) ? Encoding.UTF8 : Encoding.GetEncoding(charset.Trim('"'));
        }
        catch (ArgumentException)
        {
            encoding = Encoding.UTF8;
        }
        return encoding.GetString(bytes);
    }

    private string Request(HttpMethod method, bool post) => Send(method, post) is { } r ? ReadText(r) : "";

    private string Head()
    {
        if (Send(HttpMethod.Head, post: false) is not { } r) return "";
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"HTTP/{r.Version} {(int)r.StatusCode} {r.ReasonPhrase}\r\n");
        foreach (var h in r.Headers.Concat(r.Content.Headers)) sb.Append(h.Key).Append(": ").Append(string.Join(", ", h.Value)).Append("\r\n");
        return sb.ToString();
    }

    private bool Download(string file, bool post)
    {
        var path = _engine.Files.ResolvePath(file.Length > 0 ? file : Filename.Length > 0 ? Filename : "download.html");
        if (path is null)
        {
            _engine.ReportError($"%url: Download: \"{file}\" is outside the data directory");
            return false;
        }
        if (Send(post ? HttpMethod.Post : HttpMethod.Get, post) is not { } r) return false;
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, ReadBytes(r));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _engine.ReportError($"%url: Download: {ex.Message}");
            return false;
        }
    }

    private void Browse()
    {
        var url = Url;
        if (_engine.Host?.Ui is { } ui) ui.OpenUrl(url);
        else _engine.Host?.RaiseEvent(ZScriptEvents.OpenUrl, url);
    }

    /// <summary>
    /// <c>Params</c>/<c>PostParams</c>: without an argument the whole record; with one (<c>@u.Params("arg")</c>, KB 3039)
    /// the parameter with that name, or for a number with no such name the parameter at that position (1-based, as
    /// zScript lists are; the help says only "by key or index value"). A missing parameter is empty.
    /// </summary>
    private static ZValue Parameter(ZRecord values, IReadOnlyList<ZValue> args)
    {
        if (args.Count == 0) return ZValue.FromRecord(values.Clone());
        var key = args[0].AsString();
        if (values.ContainsKey(key)) return values[key];
        if (args[0].Kind == ZValueKind.Integer || long.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            var index = args[0].AsInteger();
            if (index >= 1 && index <= values.Count) return values.ElementAt((int)index - 1).Value;
        }
        return ZValue.Empty;
    }

    /// <summary><c>u.PostParams("name") = value</c> (KB 3039): sets one parameter (a position replaces that parameter's value).</summary>
    private static void SetParameter(ZRecord values, ZValue arg, ZValue value)
    {
        var key = arg.AsString();
        if (!values.ContainsKey(key) && (arg.Kind == ZValueKind.Integer || long.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)))
        {
            var index = arg.AsInteger();
            if (index >= 1 && index <= values.Count) key = values.ElementAt((int)index - 1).Key;
        }
        values[key] = value.AsString();
    }

    private static string Date(DateTimeOffset? d) => d?.ToString("r", CultureInfo.InvariantCulture) ?? "";

    // ------------------------------------------------------------------ members

    protected override bool TryGet(string member, IReadOnlyList<ZValue> args, out ZValue value)
    {
        value = ZValue.True;
        var content = _response?.Content.Headers;
        switch (member.ToLowerInvariant())
        {
            case "host": value = Host; return true;
            case "port": value = Port; return true;
            case "protocol": value = Protocol; return true;
            case "path": value = Path; return true;
            case "filename" or "document": value = Filename; return true;
            case "anchor" or "bookmark": value = Anchor; return true;
            case "username": value = Username; return true;
            case "password": value = Password; return true;
            case "url" or "uri": value = Url; return true;
            case "paramstr": value = Encode(_params); return true;
            case "params": value = Parameter(_params, args); return true;
            case "postparamstr": value = Encode(_postParams); return true;
            case "postparams": value = Parameter(_postParams, args); return true;
            case "contenttype": value = content?.ContentType?.ToString() ?? ""; return true;
            case "contentlength": value = content?.ContentLength ?? 0; return true;
            case "contentdate" or "contentdata": value = Date(_response?.Headers.Date); return true;
            case "contentexpires": value = Date(content?.Expires); return true;
            case "contentmodified": value = Date(content?.LastModified); return true;
            case "contentlanguage": value = content is null ? "" : string.Join(", ", content.ContentLanguage); return true;
            case "location": value = _response?.Headers.Location?.ToString() ?? ""; return true;
            case "responsecode": value = _response is null ? 0 : (int)_response.StatusCode; return true;
            case "responsetext":
                value = _response is null ? "" : $"HTTP/{_response.Version} {(int)_response.StatusCode} {_response.ReasonPhrase}";
                return true;
            case "proxyhost": value = ProxyHost; return true;
            case "proxyport": value = ProxyPort; return true;
            case "proxyusername": value = ProxyUsername; return true;
            case "proxypassword": value = ProxyPassword; return true;
            case "get": value = Request(HttpMethod.Get, post: false); return true;
            case "post": value = Request(HttpMethod.Post, post: true); return true;
            case "header" or "head": value = Head(); return true;
            case "browse": Browse(); return true;
            case "download": value = Download(Arg(args, 0).AsString(), Arg(args, 1).AsBool()); return true;
        }
        return false;
    }

    protected override bool TrySet(string member, IReadOnlyList<ZValue> args, ZValue value)
    {
        var s = value.AsString();
        switch (member.ToLowerInvariant())
        {
            case "host": Host = s; return true;
            case "port": Port = s; return true;
            case "protocol": Protocol = s; return true;
            case "path": Path = s; return true;
            case "filename" or "document": Filename = s; return true;
            case "anchor" or "bookmark": Anchor = s; return true;
            case "username": Username = s; return true;
            case "password": Password = s; return true;
            case "url" or "uri": Url = s; return true;
            case "paramstr": _params = Decode(s.TrimStart('?')); return true;
            case "params":
                if (args.Count > 0) SetParameter(_params, args[0], value);
                else _params = value.IsEmpty ? new ZRecord() : value.AsRecord().Clone();
                return true;
            case "postparamstr": _postParams = Decode(s); return true;
            case "postparams":
                if (args.Count > 0) SetParameter(_postParams, args[0], value);
                else _postParams = value.IsEmpty ? new ZRecord() : value.AsRecord().Clone();
                return true;
            case "proxyhost": ProxyHost = s; return true;
            case "proxyport": ProxyPort = s; return true;
            case "proxyusername": ProxyUsername = s; return true;
            case "proxypassword": ProxyPassword = s; return true;
        }
        return false;
    }

    public override string ToString() => Url;
}
