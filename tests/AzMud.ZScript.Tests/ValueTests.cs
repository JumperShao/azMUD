using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Tests;

/// <summary>The value model: auto-typing, list and record formats, JSON.</summary>
public sealed class ValueTests
{
    [Theory]
    [InlineData("123", true, false)]
    [InlineData("-0", true, false)]
    [InlineData("+7", true, false)]
    [InlineData("019", true, false)]
    [InlineData("1.5", true, true)]
    [InlineData(".5", true, true)]
    [InlineData("1e3", true, true)]
    [InlineData("1.2.3", false, false)]
    [InlineData("abc", false, false)]
    [InlineData("", false, false)]
    [InlineData(" 1", false, false)]
    [InlineData("3+5", false, false)]
    public void NumberDetection(string text, bool numeric, bool isFloat)
    {
        ZValue v = text;
        Assert.Equal(numeric, v.IsNumeric);
        Assert.Equal(isFloat, v.IsFloat);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("0", false)]
    [InlineData("0.0", false)]
    [InlineData("1", true)]
    [InlineData("abc", true)]
    [InlineData(" ", true)]
    public void Truthiness(string text, bool expected) => Assert.Equal(expected, ((ZValue)text).AsBool());

    [Fact]
    public void FloatFormatting()
    {
        Assert.Equal("2.5", ZValue.FromFloat(2.5).AsString());
        Assert.Equal("3", ZValue.FromFloat(3.0).AsString());
        Assert.Equal("0.333333333333333", ZValue.FromFloat(1.0 / 3).AsString());
    }

    [Fact]
    public void LargeIntegersAre64Bit()
    {
        Assert.Equal(9223372036854775807L, ((ZValue)"9223372036854775807").AsInteger());
        Assert.True(((ZValue)"99999999999999999999").IsFloat);
    }

    [Fact]
    public void ListParsingAndFormatting()
    {
        var list = ZFormat.ParseList("a|\"b|c\"|d");
        Assert.Equal(["a", "b|c", "d"], list.Strings);
        Assert.Equal("a|\"b|c\"|d", ZFormat.FormatList(list));
        Assert.Empty(ZFormat.ParseList(""));
        Assert.Equal(["a", "b"], ZFormat.ParseList("{a|b}").Strings);
        Assert.Equal(["a", ""], ZFormat.ParseList("a|").Strings);
        Assert.Equal(["say \"hi\" there"], ZFormat.ParseList("say \"hi\" there").Strings);
    }

    [Fact]
    public void RecordParsingAndFormatting()
    {
        var rec = ZFormat.ParseRecord("newbie=Helper|clantalk=\"Personal|Clan\"|helper=Helper");
        Assert.Equal("Personal|Clan", rec["clantalk"].AsString());
        Assert.Equal("Helper", rec["NEWBIE"].AsString());
        Assert.Equal("newbie=Helper|clantalk=\"Personal|Clan\"|helper=Helper", ZFormat.FormatRecord(rec));
        var map = ZFormat.ParseRecord("exits=ESW|lastSearch=[Name] like '%anthrox%'|pageNo=1");
        Assert.Equal("[Name] like '%anthrox%'", map["lastSearch"].AsString());
        Assert.True(ZFormat.LooksLikeRecord("a=1|b=2"));
        Assert.False(ZFormat.LooksLikeRecord("a=1|b"));
        Assert.False(ZFormat.LooksLikeRecord("x"));
    }

    [Fact]
    public void RecordKeepsInsertionOrderAndIsCaseInsensitive()
    {
        var rec = new ZRecord { ["b"] = 1, ["a"] = 2 };
        rec["B"] = 3;
        Assert.Equal(["b", "a"], rec.Keys);
        Assert.Equal(3, rec["b"].AsInteger());
        Assert.Equal(2, rec.IndexOfKey("A"));
        Assert.True(rec.Remove("b"));
        Assert.Equal(1, rec.IndexOfKey("a"));
    }

    [Fact]
    public void Json()
    {
        var rec = new ZRecord { ["Level"] = "20", ["Name"] = "Zugg", ["Attr"] = ZValue.FromList(new ZList(["20", "15"])) };
        Assert.Equal("{\"Level\":20,\"Name\":\"Zugg\",\"Attr\":[20,15]}", ZFormat.ToJson(ZValue.FromRecord(rec)));
        Assert.True(ZFormat.TryParseJson("{\"a\":[1,2,{\"b\":true}],\"c\":1.5,\"d\":null}", out var v));
        Assert.Equal("1", v.AsRecord()["a"].AsList()[2].AsRecord()["b"].AsString());
        Assert.Equal(1.5, v.AsRecord()["c"].AsDouble());
        Assert.False(ZFormat.TryParseJson("{oops", out _));
        Assert.Equal("\"007\"", ZFormat.ToJson("007"));
    }

    [Fact]
    public void Json_EscapesStringsAndKeys()
    {
        // The escaping is System.Text.Json's default (source-generated string metadata): quotes, backslashes and
        // control characters, plus HTML-sensitive and non-ASCII characters as \uXXXX.
        var rec = new ZRecord { ["say \"hi\""] = "tab\there\\now\r\n<b>&'é" };
        var json = ZFormat.ToJson(ZValue.FromRecord(rec));
        Assert.Equal("{\"say \\u0022hi\\u0022\":\"tab\\there\\\\now\\r\\n\\u003Cb\\u003E\\u0026\\u0027\\u00E9\"}", json);
        Assert.True(ZFormat.TryParseJson(json, out var back));
        Assert.Equal("tab\there\\now\r\n<b>&'é", back.AsRecord()["say \"hi\""].AsString());
        Assert.Equal("\"a\\u0022b\"", ZFormat.ToJson("a\"b"));
    }

    [Fact]
    public void Json_Indented()
    {
        var rec = new ZRecord { ["Name"] = "Zugg", ["Attr"] = ZValue.FromList(new ZList(["20", "x"])) };
        Assert.Equal("{\n  \"Name\": \"Zugg\",\n  \"Attr\": [\n    20,\n    \"x\"\n  ]\n}",
            ZFormat.ToIndentedJson(ZValue.FromRecord(rec)).ReplaceLineEndings("\n"));
        Assert.Equal("\"plain\"", ZFormat.ToIndentedJson("plain"));
    }

    [Fact]
    public void Conversions()
    {
        ZValue list = ZValue.FromList(new ZList(["x", "y"]));
        Assert.Equal("x|y", list.AsString());
        Assert.Equal(2, ((ZValue)"a=1|b=2").AsRecord().Count);
        Assert.Equal(["1", "2"], ((ZValue)"a=1|b=2").AsList().Strings.Take(0).Concat(ZValue.FromRecord(((ZValue)"a=1|b=2").AsRecord()).AsList().Strings));
        Assert.True(ZValue.Null.IsEmpty);
        Assert.Equal("", ZValue.Null.AsString());
        Assert.Equal(-3, ((ZValue)"-3.7").AsInteger());
    }
}
