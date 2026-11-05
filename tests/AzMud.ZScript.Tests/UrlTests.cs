using System.Net;
using System.Text;

namespace AzMud.ZScript.Tests;

/// <summary>%url objects, with a fake HTTP handler (no request reaches the network).</summary>
public sealed class UrlTests : ScriptTestBase, IDisposable
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string? Body, string? Auth)> Requests { get; } = new();

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content?.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
            Requests.Add((request.Method, request.RequestUri!.ToString(), body, request.Headers.Authorization?.ToString()));
            var response = new HttpResponseMessage(request.RequestUri!.AbsolutePath == "/missing" ? HttpStatusCode.NotFound : HttpStatusCode.OK)
            {
                Content = new StringContent(request.Method == HttpMethod.Post ? "posted " + body : "<html>hello</html>", Encoding.UTF8, "text/html"),
                RequestMessage = request,
            };
            response.Content.Headers.ContentLanguage.Add("en");
            return response;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(Send(request, cancellationToken));
    }

    private static readonly FakeHandler Handler = new();
    private readonly string _dir;

    public UrlTests() : this(Directory.CreateTempSubdirectory("azmud-url-").FullName) { }

    private UrlTests(string dir) : base(new ZScriptOptions { DataDirectory = dir, HttpHandler = Handler }) => _dir = dir;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void HelpExample_Get()
    {
        Run("u = %url(\"www.google.com\");#SHOW @u.Get");
        Assert.Equal(["<html>hello</html>"], Host.Shown);
        Assert.Contains(Handler.Requests, r => r.Method == HttpMethod.Get && r.Url == "http://www.google.com/");
        Assert.Equal("200", EvalText("@u.ResponseCode"));
        Assert.Equal("text/html; charset=utf-8", EvalText("@u.ContentType"));
        Assert.Equal("18", EvalText("@u.ContentLength"));
        Assert.Equal("en", EvalText("@u.ContentLanguage"));
        Assert.StartsWith("HTTP/1.1 200", EvalText("@u.ResponseText"));
        AssertNoErrors();
    }

    [Fact]
    public void HelpExample_Post()
    {
        Run("""
            u = %url("www.server.com")
            @u.PostParams.name = zugg
            @u.PostParams.key = value
            s = @u.Post
            """);
        Assert.Equal("posted name=zugg&key=value", Var("s"));
        Assert.Equal("name=zugg&key=value", EvalText("@u.PostParamStr"));
        Assert.Contains(Handler.Requests, r => r.Method == HttpMethod.Post && r.Url == "http://www.server.com/" && r.Body == "name=zugg&key=value");
        AssertNoErrors();
    }

    [Fact]
    public void KbExample_PostParamsWithArguments()
    {
        // KB 3039 (the online revision of the %url help): u.PostParams("name") = value sets one POST parameter.
        Run("""
            u = %url("www.server.com")
            u.PostParams("name") = zugg
            u.PostParams("key") = value
            s = @u.Post
            """);
        Assert.Equal("posted name=zugg&key=value", Var("s"));
        Assert.Contains(Handler.Requests, r => r.Method == HttpMethod.Post && r.Url == "http://www.server.com/" && r.Body == "name=zugg&key=value");
        Assert.Equal("zugg", EvalText("@u.PostParams(\"name\")"));
        Assert.Equal("value", EvalText("@u.PostParams(2)")); // by index (1-based)
        Run("u.PostParams(1) = bob");
        Assert.Equal("name=bob&key=value", EvalText("@u.PostParamStr"));
        AssertNoErrors();
    }

    [Fact]
    public void KbExample_ParamsWithArgument()
    {
        // KB 3039: u = %url("http://www.whatever.com/script.php?arg=value"); #SHOW @u.Params("arg") displays "value".
        Run("u = %url(\"http://www.whatever.com/script.php?arg=value\");#SHOW @u.Params(\"arg\")");
        Assert.Equal(["value"], Host.Shown);
        Assert.Equal("value", EvalText("@u.Params(1)"));
        Assert.Equal("", EvalText("@u.Params(\"missing\")"));
        Run("u.Params(\"page\") = 2");
        Assert.Equal("http://www.whatever.com/script.php?arg=value&page=2", EvalText("@u.URL"));
        // Without an argument Params is still the whole record.
        Assert.Equal("value", EvalText("@u.Params.arg"));
        AssertNoErrors();
    }

    [Fact]
    public void UrlParts()
    {
        Run("u = %url(\"https://bob:secret@example.com:8080/dir/sub/page.html?a=1&b=two%20words#top\")");
        Assert.Equal("https", EvalText("@u.Protocol"));
        Assert.Equal("example.com", EvalText("@u.Host"));
        Assert.Equal("8080", EvalText("@u.Port"));
        Assert.Equal("/dir/sub/", EvalText("@u.Path"));
        Assert.Equal("page.html", EvalText("@u.Filename"));
        Assert.Equal("top", EvalText("@u.Anchor"));
        Assert.Equal("bob", EvalText("@u.Username"));
        Assert.Equal("secret", EvalText("@u.Password"));
        Assert.Equal("two words", EvalText("@u.Params.b"));
        Assert.Equal("a=1&b=two%20words", EvalText("@u.ParamStr"));
        Run("u.Host = other.org;u.Port = \"\";u.Params.c = 3;u.Anchor = \"\"");
        Assert.Equal("https://bob:secret@other.org/dir/sub/page.html?a=1&b=two%20words&c=3", EvalText("@u.URL"));
        Run("u.URL = \"http://x.net/a\";u.ParamStr = \"q=1\"");
        Assert.Equal("http://x.net/a?q=1", EvalText("@u.URL"));
        Run("#CALL @u.Get");
        Assert.Contains(Handler.Requests, r => r.Url == "http://x.net/a?q=1");
        AssertNoErrors();
    }

    [Fact]
    public void BasicAuthenticationAndHeader()
    {
        Run("u = %url(\"http://auth.example/\");u.Username = zugg;u.Password = pw;h = @u.Header");
        Assert.Contains(Handler.Requests, r => r.Method == HttpMethod.Head && r.Auth == "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("zugg:pw")));
        Assert.StartsWith("HTTP/1.1 200 OK", Var("h"));
        Assert.Contains("Content-Type: text/html; charset=utf-8", Var("h"));
        AssertNoErrors();
    }

    [Fact]
    public void ErrorResponses()
    {
        Run("u = %url(\"http://example.com/missing\");s = @u.Get");
        Assert.Equal("404", EvalText("@u.ResponseCode"));
        AssertNoErrors();
    }

    [Fact]
    public void Browse()
    {
        Run("u = %url(\"www.zuggsoft.com\");#CALL @u.Browse");
        Assert.Contains(Host.Events, e => e.Name == ZScriptEvents.OpenUrl && e.Args[0] == "http://www.zuggsoft.com/");
        Host.FakeUi = new FakeUi();
        Run("#CALL @u.Browse");
        Assert.Equal(["http://www.zuggsoft.com/"], Host.FakeUi.Urls);
    }

    [Fact]
    public void DownloadStaysInTheDataDirectory()
    {
        Run("u = %url(\"http://example.com/page.html\");ok = @u.Download(\"saved.html\")");
        Assert.Equal("1", Var("ok"));
        Assert.Equal("<html>hello</html>", File.ReadAllText(Path.Combine(_dir, "saved.html")));
        Run("#CALL @u.Download(\"posted.txt\", 1)");
        Assert.StartsWith("posted", File.ReadAllText(Path.Combine(_dir, "posted.txt")));
        Run("ok = @u.Download(\"../escape.html\")");
        Assert.Equal("0", Var("ok"));
        Assert.Contains(Host.Errors, e => e.Contains("outside the data directory"));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(_dir)!, "escape.html")));
    }
}
