using System.Text;
using AzMud.Client.Ansi;

namespace AzMud.Client.Tests.Ansi;

public class TextDecoderTests
{
    [Fact]
    public void Utf8_characters_split_across_packets_decode_correctly()
    {
        var bytes = Encoding.UTF8.GetBytes("héllo ☃ \U0001F600!");
        var decoder = new IncrementalTextDecoder();
        var sb = new StringBuilder();
        foreach (var b in bytes) sb.Append(decoder.Decode([b]));
        Assert.Equal("héllo ☃ \U0001F600!", sb.ToString());
    }

    [Fact]
    public void Invalid_utf8_falls_back_to_latin1()
    {
        var decoder = new IncrementalTextDecoder();
        // 0xE9 alone is Latin-1 "é" but invalid UTF-8.
        Assert.Equal("café ok é", decoder.Decode([.. "caf"u8, 0xE9, .. " ok "u8, 0xC3, 0xA9]));
    }

    [Fact]
    public void Replacement_character_without_fallback()
    {
        var decoder = new IncrementalTextDecoder(latin1Fallback: false);
        Assert.Equal("a�b", decoder.Decode([(byte)'a', 0xE9, (byte)'b']));
    }

    [Fact]
    public void Incomplete_character_is_flushed()
    {
        var decoder = new IncrementalTextDecoder(latin1Fallback: false);
        Assert.Equal("x", decoder.Decode([(byte)'x', 0xE2, 0x98]));
        Assert.Equal("�", decoder.Flush());
    }

    [Fact]
    public void Encoding_can_be_changed()
    {
        var decoder = new IncrementalTextDecoder(TextEncodings.Resolve("latin1"));
        Assert.Equal("é", decoder.Decode([0xE9]));
        decoder.Encoding = Encoding.UTF8;
        Assert.Equal("é", decoder.Decode([0xC3, 0xA9]));
    }

    [Theory]
    [InlineData("utf-8", 65001)]
    [InlineData("UTF8", 65001)]
    [InlineData("gbk", 936)]
    [InlineData("GBK", 936)]
    [InlineData("gb2312", 936)]
    [InlineData("", 65001)]
    [InlineData(null, 65001)]
    [InlineData("nonsense-charset", 65001)]
    [InlineData("iso-8859-1", 28591)]
    [InlineData("latin1", 28591)]
    [InlineData("cp1252", 1252)]
    [InlineData("cp437", 437)]
    [InlineData("windows-1251", 1251)]
    [InlineData("us-ascii", 1252)] // cMUD's "ASCII": the Windows ANSI code page, so 8-bit bytes are not "?"
    public void Encoding_names_resolve(string? name, int codePage)
    {
        Assert.Equal(codePage, TextEncodings.Resolve(name).CodePage);
    }

    [Fact]
    public void Utf8_encoding_has_no_bom()
    {
        Assert.Empty(TextEncodings.Resolve("utf-8").GetPreamble());
    }

    [Fact]
    public void Gbk_decodes_and_encodes_chinese_text()
    {
        var encoding = TextEncodings.Resolve("gbk");
        Assert.Equal(936, encoding.CodePage);
        const string text = "中文 mud 测试";
        byte[] bytes = encoding.GetBytes(text);
        Assert.Equal(text, encoding.GetString(bytes));
        Assert.Equal(text, new IncrementalTextDecoder(encoding).Decode(bytes));
    }

    [Fact]
    public void Code_page_437_box_drawing()
    {
        var decoder = new IncrementalTextDecoder(TextEncodings.Resolve("cp437"));
        Assert.Equal("╔═╗", decoder.Decode([0xC9, 0xCD, 0xBB]));
    }

    [Fact]
    public void Ascii_decodes_the_8_bit_bytes_as_cmud_did_not_as_question_marks()
    {
        // Aardwolf's room "-=]·Sn00bie HQ·[=-" with the middle dot as byte 0xB7.
        byte[] bytes = [.. "-=]"u8.ToArray(), 0xB7, .. "Sn00bie HQ"u8.ToArray(), 0xB7, .. "[=-"u8.ToArray()];
        var decoder = new IncrementalTextDecoder(TextEncodings.Resolve("ascii"));
        Assert.Equal("-=]·Sn00bie HQ·[=-", decoder.Decode(bytes));
        // The default (UTF-8 with the Latin-1 fallback) reads the same bytes the same way.
        Assert.Equal("-=]·Sn00bie HQ·[=-", new IncrementalTextDecoder(TextEncodings.Resolve(null)).Decode(bytes));
    }
}
