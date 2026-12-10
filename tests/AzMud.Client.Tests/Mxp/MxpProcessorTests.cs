using AzMud.Client.Ansi;
using AzMud.Client.Mxp;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Mxp;

public class MxpProcessorTests
{
    private const string Secure = "\x1B[1z";
    private static readonly AnsiPalette P = AnsiPalette.ZMud;

    private sealed class Probe
    {
        public Probe(MxpOptions? options = null)
        {
            Mxp = new MxpProcessor(options);
            Parser = new AnsiParser();
            Parser.Mxp = Mxp;
            Parser.LineCompleted += Lines.Add;
            Mxp.Reply += Replies.Add;
            Mxp.TagReceived += Tags.Add;
            Mxp.RoomInfo += (k, t) => Rooms.Add((k, t));
            Mxp.VariableSet += (n, v) => Variables.Add((n, v));
            Mxp.EntityChanged += Entities.Add;
            Mxp.LinksExpired += n => Expired.Add(n);
            Mxp.MediaRequested += Media.Add;
            Mxp.WindowLine += (w, l) => Windows.Add((w, l));
            Mxp.PromptText += Prompts.Add;
            Mxp.Disabled += () => DisabledCount++;
            Mxp.ElementClosed += Closed.Add;
        }

        public MxpProcessor Mxp { get; }
        public AnsiParser Parser { get; }
        public List<StyledLine> Lines { get; } = new();
        public List<string> Replies { get; } = new();
        public List<MxpTagEventArgs> Tags { get; } = new();
        public List<(MxpRoomInfoKind Kind, string Text)> Rooms { get; } = new();
        public List<(string Name, string Value)> Variables { get; } = new();
        public List<MxpEntityChange> Entities { get; } = new();
        public List<string?> Expired { get; } = new();
        public List<MediaRequest> Media { get; } = new();
        public List<(string Window, StyledLine Line)> Windows { get; } = new();
        public List<string> Prompts { get; } = new();
        public List<MxpElementEventArgs> Closed { get; } = new();
        public int DisabledCount { get; private set; }

        public List<string> Texts => Lines.Select(l => l.Text).ToList();

        public Probe Feed(params string[] chunks)
        {
            foreach (var c in chunks) Parser.Feed(c);
            return this;
        }

        public StyledLine Line(string text) => Feed(text + "\n").Lines[^1];
    }

    private static TextStyle StyleOf(StyledLine line, string text) => line.StyleAt(line.Text.IndexOf(text, StringComparison.Ordinal));

    private static MxpLink LinkOf(StyledLine line, string text) => MxpLink.Parse(StyleOf(line, text).Link!);

    // ------------------------------------------------------------------ open tags

    [Theory]
    [InlineData("b", TextAttributes.Bold)]
    [InlineData("BOLD", TextAttributes.Bold)]
    [InlineData("strong", TextAttributes.Bold)]
    [InlineData("i", TextAttributes.Italic)]
    [InlineData("em", TextAttributes.Italic)]
    [InlineData("Italic", TextAttributes.Italic)]
    [InlineData("u", TextAttributes.Underline)]
    [InlineData("underline", TextAttributes.Underline)]
    [InlineData("s", TextAttributes.Strikethrough)]
    [InlineData("strikeout", TextAttributes.Strikethrough)]
    public void Formatting_tags_in_open_mode(string tag, TextAttributes expected)
    {
        var line = new Probe().Line($"plain <{tag}>styled</{tag}> after");
        Assert.Equal("plain styled after", line.Text);
        Assert.Equal(expected, StyleOf(line, "styled").Attributes);
        Assert.Equal(TextStyle.Default, StyleOf(line, "after"));
    }

    [Fact]
    public void Color_tag_with_names_hex_and_named_attributes()
    {
        var line = new Probe().Line("<color red>r</color><c #00FF00 blue>g</c><COLOR fore=white back=#123>w</COLOR><color bogus>d</color>");
        Assert.Equal(RgbColor.FromHex("#FF0000"), StyleOf(line, "r").Foreground);
        Assert.Equal(RgbColor.FromHex("#00FF00"), StyleOf(line, "g").Foreground);
        Assert.Equal(RgbColor.FromHex("#0000FF"), StyleOf(line, "g").Background);
        Assert.Equal(RgbColor.FromHex("#FFFFFF"), StyleOf(line, "w").Foreground);
        Assert.Equal(RgbColor.FromHex("#112233"), StyleOf(line, "w").Background);
        Assert.Equal(TextStyle.Default, StyleOf(line, "d")); // unknown colour name: no change
    }

    [Fact]
    public void An_opening_tags_arguments_can_be_changed_before_it_is_acted_on()
    {
        // cMUD's #MXPTRIG {color red} {%mxp.fore=Blue} "" "Prompt|NoCr": "the Fore argument of the tag is changed from red to Blue".
        var probe = new Probe();
        var opened = new List<string>();
        probe.Mxp.ElementOpening += e =>
        {
            opened.Add(e.Name);
            if (e.Attributes is IDictionary<string, string> a && a.TryGetValue("fore", out var fore) && fore == "red") a["fore"] = "Blue";
        };
        var line = probe.Line("<color red>r</color> <b>b</b>");
        Assert.Equal(RgbColor.FromHex("#0000FF"), StyleOf(line, "r").Foreground);
        Assert.Equal(["COLOR", "B"], opened);
    }

    [Fact]
    public void Font_tag_sets_colours()
    {
        var line = new Probe().Line("<font Arial 12 yellow>x</font>");
        Assert.Equal(RgbColor.FromHex("#FFFF00"), StyleOf(line, "x").Foreground);
    }

    [Fact]
    public void High_tag_brightens()
    {
        var line = new Probe().Line("\x1B[31m<h>hi</h>\x1B[0m<high>def</high>");
        Assert.Equal(P[9], StyleOf(line, "hi").Foreground);
        Assert.Equal(P[15], StyleOf(line, "def").Foreground);
    }

    [Fact]
    public void Mxp_styles_combine_with_ansi_styles()
    {
        var line = new Probe().Line("\x1B[44m<b><color red>x</color></b>");
        var s = StyleOf(line, "x");
        Assert.Equal(RgbColor.FromHex("#FF0000"), s.Foreground);
        Assert.Equal(P[4], s.Background);
        Assert.True(s.Has(TextAttributes.Bold));
    }

    [Fact]
    public void Open_tags_close_at_the_end_of_the_line()
    {
        var p = new Probe().Feed("<b>bold\nnot bold</b> still plain\n");
        Assert.True(StyleOf(p.Lines[0], "bold").Has(TextAttributes.Bold));
        Assert.Equal(TextStyle.Default, p.Lines[1].StyleAt(0));
        Assert.Equal("not bold still plain", p.Lines[1].Text); // stray </b> is dropped
    }

    [Fact]
    public void Secure_tags_stay_open_across_lines()
    {
        var p = new Probe().Feed(Secure + "<b>one\ntwo</b>\n");
        Assert.True(p.Lines[1].StyleAt(0).Has(TextAttributes.Bold));
    }

    [Fact]
    public void Tags_split_across_chunks()
    {
        var p = new Probe().Feed("a <", "co", "lor re", "d>red</co", "lor> b\n");
        Assert.Equal("a red b", p.Lines[0].Text);
        Assert.Equal(RgbColor.FromHex("#FF0000"), StyleOf(p.Lines[0], "red").Foreground);
    }

    // ------------------------------------------------------------------ modes

    [Fact]
    public void Secure_tags_are_literal_in_open_mode()
    {
        var p = new Probe();
        var line = p.Line("say '<send>look</send>'");
        Assert.Equal("say '<send>look</send>'", line.Text);
        Assert.Null(line.StyleAt(6).Link);
    }

    [Fact]
    public void Locked_line_shows_tags_verbatim_then_reverts()
    {
        var p = new Probe().Feed("\x1B[2z<b>&lt;</b>\n<b>x</b>\n");
        Assert.Equal("<b>&lt;</b>", p.Lines[0].Text);
        Assert.Equal("x", p.Lines[1].Text);
    }

    [Fact]
    public void Lock_modes_change_the_default()
    {
        var p = new Probe();
        p.Feed("\x1B[7z<b>locked</b>\n<b>still locked</b>\n");
        Assert.Equal(MxpMode.Locked, p.Mxp.DefaultMode);
        Assert.Equal(["<b>locked</b>", "<b>still locked</b>"], p.Texts);

        p.Feed("\x1B[6z<send>go</send>\n<send>go2</send>\n");
        Assert.Equal(MxpMode.Secure, p.Mxp.DefaultMode);
        Assert.NotNull(StyleOf(p.Lines[^1], "go2").Link);

        p.Feed("\x1B[5z<send>x</send>\n");
        Assert.Equal(MxpMode.Open, p.Mxp.DefaultMode);
        Assert.Equal("<send>x</send>", p.Texts[^1]);
    }

    [Fact]
    public void Reset_closes_everything_and_returns_to_open()
    {
        var p = new Probe().Feed("\x1B[6z<b><color red>x\x1B[3zy</color>\n");
        Assert.Equal(MxpMode.Open, p.Mxp.DefaultMode);
        Assert.Equal(TextStyle.Default, StyleOf(p.Lines[0], "y"));
        Assert.Empty(p.Mxp.OpenElements);
    }

    [Fact]
    public void Temp_secure_applies_to_the_next_tag_only()
    {
        var p = new Probe();
        // "Remember to set secure mode when closing the tag also" (MXP spec)
        var line = p.Line("\x1B[4z<send>ok\x1B[4z</send> <send>no</send>");
        Assert.Equal("ok <send>no</send>", line.Text);
        Assert.NotNull(StyleOf(line, "ok").Link);

        line = p.Line("\x1B[4zx<send>no</send>"); // not immediately followed by '<'
        Assert.Equal("x<send>no</send>", line.Text);
    }

    // ------------------------------------------------------------------ links

    [Fact]
    public void Send_with_href_hint_and_menu()
    {
        var line = new Probe().Line(Secure + "There is some <send 'buy bread|examine bread|steal bread' 'buy|examine|steal'>bread</send> here.");
        Assert.Equal("There is some bread here.", line.Text);
        var s = StyleOf(line, "bread");
        Assert.True(s.Has(TextAttributes.Underline));
        var link = MxpLink.Parse(s.Link!);
        Assert.Equal(MxpLinkKind.Send, link.Kind);
        Assert.Equal(["buy bread", "examine bread", "steal bread"], link.Commands);
        Assert.True(link.IsMenu);
        Assert.Equal("buy", link.Tooltip);
        Assert.Equal([("buy", "buy bread"), ("examine", "examine bread"), ("steal", "steal bread")], link.MenuItems);
        Assert.Null(StyleOf(line, "here").Link);
    }

    [Fact]
    public void Send_hint_with_extra_tooltip_entry()
    {
        var line = new Probe().Line(Secure + "<send 'hello|command1|command2' 'help me|First command|Second command'>test</send>");
        var link = LinkOf(line, "test");
        Assert.Equal("help me", link.Tooltip);
        Assert.Equal([("help me", "hello"), ("First command", "command1"), ("Second command", "command2")], link.MenuItems);

        var line2 = new Probe().Line(Secure + "<send 'a|b' 'tip|A|B'>x</send>");
        Assert.Equal([("A", "a"), ("B", "b")], LinkOf(line2, "x").MenuItems);
    }

    [Fact]
    public void Send_without_href_uses_its_text_and_text_placeholder()
    {
        var p = new Probe();
        var line = p.Line(Secure + "<send>north</send> <send href=\"look &text;\" hint=\"Look at &text;\">sword</send>");
        Assert.Equal(["north"], LinkOf(line, "north").Commands);
        var link = LinkOf(line, "sword");
        Assert.Equal(["look sword"], link.Commands);
        Assert.Equal("Look at sword", link.Tooltip);
    }

    [Fact]
    public void Send_prompt_and_expire_flags()
    {
        var line = new Probe().Line(Secure + "<send href='tell bob ' prompt expire=bob>Bob</send>");
        var link = LinkOf(line, "Bob");
        Assert.True(link.Prompt);
        Assert.Equal("bob", link.Expire);
    }

    [Fact]
    public void Send_left_open_keeps_its_link_on_the_next_line()
    {
        var p = new Probe().Feed(Secure + "<send>first\n" + Secure + "second</send> end\n");
        Assert.Equal(["first"], LinkOf(p.Lines[0], "first").Commands);
        Assert.Equal(["first"], LinkOf(p.Lines[1], "second").Commands);
        Assert.Null(StyleOf(p.Lines[1], "end").Link);
    }

    [Fact]
    public void Anchor_links()
    {
        var line = new Probe().Line(Secure + "Visit <a 'http://www.zuggsoft.com' 'Zugg Software'>us</a> or <a>http://example.com</a>");
        var a = LinkOf(line, "us");
        Assert.Equal(MxpLinkKind.Url, a.Kind);
        Assert.Equal("http://www.zuggsoft.com", a.Url);
        Assert.Equal("Zugg Software", a.Tooltip);
        Assert.Equal("http://example.com", LinkOf(line, "http").Url);
    }

    [Fact]
    public void Links_are_not_underlined_when_disabled()
    {
        var line = new Probe(new MxpOptions { UnderlineLinks = false }).Line(Secure + "<send>x</send>");
        Assert.False(StyleOf(line, "x").Has(TextAttributes.Underline));
        Assert.NotNull(StyleOf(line, "x").Link);
    }

    [Fact]
    public void Expire_tag()
    {
        var p = new Probe().Feed(Secure + "<expire bob><expire>\n");
        Assert.Equal(["bob", null], p.Expired);
        Assert.True(MxpLink.IsExpiredBy(MxpLink.ForSend(["x"], expire: "Bob").Format(), "bob"));
        Assert.False(MxpLink.IsExpiredBy(MxpLink.ForSend(["x"], expire: "other").Format(), "bob"));
        Assert.True(MxpLink.IsExpiredBy(MxpLink.ForSend(["x"]).Format(), null));
        Assert.False(MxpLink.IsExpiredBy("http://plain.url", null));
    }

    [Fact]
    public void Link_encoding_round_trips_special_characters()
    {
        var link = MxpLink.ForSend(["say a&b=c|d", "look"], ["tip & more"], prompt: true, expire: "x y");
        var parsed = MxpLink.Parse(link.Format());
        Assert.Equal(link.Commands, parsed.Commands);
        Assert.Equal(link.Hints, parsed.Hints);
        Assert.True(parsed.Prompt);
        Assert.Equal("x y", parsed.Expire);
        Assert.StartsWith("mxp:send?cmd=", link.Format());
        Assert.Equal("http://a.b/?q=1&r=2", MxpLink.Parse(MxpLink.ForUrl("http://a.b/?q=1&r=2").Format()).Url);
        Assert.Equal("https://raw", MxpLink.Parse("https://raw").Url);
    }

    // ------------------------------------------------------------------ entities

    [Fact]
    public void Standard_entities()
    {
        var line = new Probe().Line("&lt;tag&gt; &amp; &quot;q&quot; &apos;a&apos; x&nbsp;y &#65;&#x42;&#X43;");
        Assert.Equal("<tag> & \"q\" 'a' x y ABC", line.Text);
    }

    [Theory]
    [InlineData("AT&T rocks")]
    [InlineData("a & b")]
    [InlineData("&unknown; entity")]
    [InlineData("&#99999999; big")]
    [InlineData("trailing &")]
    [InlineData("&;")]
    public void Unknown_or_malformed_entities_are_literal(string text)
    {
        Assert.Equal(text, new Probe().Line(text).Text);
    }

    [Fact]
    public void Entity_split_across_chunks()
    {
        var p = new Probe().Feed("a &a", "m", "p; b\n");
        Assert.Equal("a & b", p.Lines[0].Text);
    }

    [Fact]
    public void Custom_entities_define_delete_add_remove()
    {
        var p = new Probe();
        p.Feed(Secure + "<!ENTITY hp 100 DESC='Hit points' PUBLISH>\nHP: &hp;\n");
        Assert.Equal(["HP: 100"], p.Texts); // the definition line leaves no blank line
        Assert.Equal(new MxpEntityChange("hp", "100", false, true, "Hit points"), p.Entities[0]);
        Assert.Equal("100", p.Mxp.Entities["HP"]);

        p.Feed(Secure + "<!EN items sword ADD><!EN items shield ADD><!EN items sword REMOVE>\n");
        Assert.Equal("shield", p.Mxp.Entities["items"]);

        p.Feed(Secure + "<!ENTITY hp DELETE>\n&hp;\n");
        Assert.Equal("&hp;", p.Texts[^1]);
        Assert.Null(p.Entities[^1].Value);
    }

    [Fact]
    public void Entity_definitions_require_secure_mode()
    {
        var p = new Probe().Feed("<!ENTITY x 1>\n&x;\n");
        Assert.Equal(["<!ENTITY x 1>", "&x;"], p.Texts);
    }

    [Fact]
    public void Var_tag_sets_entity_and_variable_and_displays_text()
    {
        var p = new Probe().Feed(Secure + "HP: <VAR hp>42</VAR>\n");
        Assert.Equal(["HP: 42"], p.Texts);
        Assert.Equal([("hp", "42")], p.Variables);
        Assert.Equal("42", p.Mxp.Entities["hp"]);
    }

    // ------------------------------------------------------------------ custom elements

    [Fact]
    public void Custom_element_expands_its_definition()
    {
        var p = new Probe().Feed(Secure + "<!ELEMENT boldred '<color red><b>'>\n" + Secure + "<boldred>X</boldred> y\n");
        var line = p.Lines.Single();
        Assert.Equal("X y", line.Text);
        Assert.Equal(RgbColor.FromHex("#FF0000"), StyleOf(line, "X").Foreground);
        Assert.True(StyleOf(line, "X").Has(TextAttributes.Bold));
        Assert.Equal(TextStyle.Default, StyleOf(line, "y"));
    }

    [Fact]
    public void Custom_element_attributes_named_positional_and_default()
    {
        var p = new Probe().Feed(Secure + "<!ELEMENT go '<send href=\"go &dir;\" hint=\"&hint;\">' ATT='dir=north hint'>\n" +
                                 Secure + "<go dir=south>S</go> <go>N</go> <go east 'Go east'>E</go>\n");
        var line = p.Lines.Single();
        Assert.Equal(["go south"], LinkOf(line, "S").Commands);
        Assert.Equal(["go north"], LinkOf(line, "N").Commands);
        var e = LinkOf(line, "E");
        Assert.Equal(["go east"], e.Commands);
        Assert.Equal("Go east", e.Tooltip);
    }

    [Fact]
    public void Custom_element_with_text_placeholder()
    {
        var p = new Probe().Feed(Secure + "<!ELEMENT ex '<send href=\"&text;\"><color cyan>'>\n" + Secure + "Exits: <ex>north</ex> <ex>up</ex>\n");
        var line = p.Lines.Single();
        Assert.Equal("Exits: north up", line.Text);
        Assert.Equal(["north"], LinkOf(line, "north").Commands);
        Assert.Equal(["up"], LinkOf(line, "up").Commands);
        Assert.Equal(RgbColor.FromHex("#00FFFF"), StyleOf(line, "up").Foreground);
    }

    [Fact]
    public void Open_custom_elements_work_in_open_mode_others_do_not()
    {
        var p = new Probe().Feed(Secure + "<!ELEMENT hi '<b>' OPEN><!ELEMENT sec '<i>'>\n<hi>a</hi><sec>b</sec>\n");
        var line = p.Lines.Single();
        Assert.Equal("a<sec>b</sec>", line.Text);
        Assert.True(StyleOf(line, "a").Has(TextAttributes.Bold));
    }

    [Fact]
    public void Empty_elements_and_delete()
    {
        var p = new Probe().Feed(Secure + "<!ELEMENT star '<color yellow>*' EMPTY>\n" + Secure + "<star>x\n");
        var line = p.Lines.Single();
        Assert.Equal("*x", line.Text);
        Assert.Equal(RgbColor.FromHex("#FFFF00"), StyleOf(line, "*").Foreground);
        Assert.Equal(TextStyle.Default, StyleOf(line, "x"));

        p.Feed(Secure + "<!ELEMENT star DELETE>\n" + Secure + "<star>\n");
        Assert.Equal("<star>", p.Texts[^1]);
    }

    [Fact]
    public void Attlist_replaces_attributes()
    {
        var p = new Probe().Feed(Secure + "<!EL t '<send href=\"&cmd;\">'><!ATTLIST t 'cmd=smile'>\n" + Secure + "<t>x</t>\n");
        Assert.Equal(["smile"], LinkOf(p.Lines.Single(), "x").Commands);
    }

    [Fact]
    public void Element_flags_room_info_variables_and_prompt()
    {
        var p = new Probe().Feed(
            Secure + "<!ELEMENT RName FLAG=RoomName><!ELEMENT hp FLAG='set hitpoints'><!ELEMENT pr FLAG=Prompt>\n" +
            Secure + "<RName>Town Square</RName>\n" +
            Secure + "HP <hp>77</hp> <pr>&gt;</pr>\n");
        Assert.Equal([(MxpRoomInfoKind.Name, "Town Square")], p.Rooms);
        Assert.Equal([("hitpoints", "77")], p.Variables);
        Assert.Equal([">"], p.Prompts);
        Assert.Equal(["Town Square", "HP 77 >"], p.Texts);
    }

    [Fact]
    public void Built_in_room_tags()
    {
        var p = new Probe().Feed(Secure + "<RName>The Temple</RName>\n" + Secure + "<RDesc>A quiet place.\n" + Secure + "Very quiet.</RDesc>\n" +
                                 Secure + "<RExits>Exits: <Ex>north</Ex> <Ex>south</Ex></RExits>\n" + Secure + "<RNum>1234</RNum>\n");
        Assert.Equal((MxpRoomInfoKind.Name, "The Temple"), p.Rooms[0]);
        Assert.Equal((MxpRoomInfoKind.Description, "A quiet place.Very quiet."), p.Rooms[1]);
        Assert.Equal((MxpRoomInfoKind.Exits, "Exits: north south"), p.Rooms[2]);
        Assert.Equal((MxpRoomInfoKind.Number, "1234"), p.Rooms[3]);
        Assert.Equal(["north"], LinkOf(p.Lines[3], "north").Commands);
    }

    [Fact]
    public void Line_tags_for_room_name_desc_and_exits()
    {
        var p = new Probe().Feed("\x1B[10zThe Market\n\x1B[11zStalls everywhere.\n\x1B[12zExits: east\nplain\n");
        Assert.Equal([(MxpRoomInfoKind.Name, "The Market"), (MxpRoomInfoKind.Description, "Stalls everywhere."), (MxpRoomInfoKind.Exits, "Exits: east")], p.Rooms);
        Assert.Equal(["The Market", "Stalls everywhere.", "Exits: east", "plain"], p.Texts);
    }

    [Fact]
    public void User_defined_line_tags()
    {
        var p = new Probe().Feed(Secure + "<!ELEMENT Chat '<color green>' TAG=20>\n\x1B[20zBob: hi\nnormal\n");
        Assert.Equal(RgbColor.FromHex("#008000"), p.Lines[0].StyleAt(0).Foreground);
        Assert.Equal(TextStyle.Default, p.Lines[1].StyleAt(0));
    }

    // ------------------------------------------------------------------ replies and events

    [Fact]
    public void Version_reply_and_style_version()
    {
        var p = new Probe().Feed(Secure + "<VERSION>\n" + Secure + "<VERSION 1.2>\n");
        Assert.Equal([$"\x1B[1z<VERSION MXP=1.0 CLIENT=azMUD VERSION={AzMud.Client.Telnet.TelnetSessionOptions.DefaultClientVersion}>"], p.Replies);
        Assert.Equal("1.2", p.Mxp.StyleVersion);
        Assert.Empty(p.Lines);
    }

    [Fact]
    public void Support_reply()
    {
        var p = new Probe().Feed(Secure + "<SUPPORT>\n" + Secure + "<SUPPORT send image.url foo color.*>\n");
        Assert.StartsWith("\x1B[1z<SUPPORTS ", p.Replies[0]);
        Assert.Contains("+send", p.Replies[0]);
        Assert.Contains("+b ", p.Replies[0]);
        Assert.Equal("\x1B[1z<SUPPORTS +send +image.url -foo +color.fore +color.back>", p.Replies[1]);
    }

    [Fact]
    public void Media_tags()
    {
        var p = new Probe().Feed(Secure + "<SOUND fname=hit.wav V=50 L=2 P=70 T=combat U=http://x/><MUSIC theme.mid C=0 L=-1><SOUND Off>\n");
        Assert.Equal(new MediaRequest(MediaKind.Sound, "hit.wav", 50, 2, 70, true, "combat", "http://x/"), p.Media[0]);
        Assert.Equal(MediaKind.Music, p.Media[1].Kind);
        Assert.Equal(-1, p.Media[1].Repeats);
        Assert.False(p.Media[1].Continue);
        Assert.True(p.Media[2].IsStop);
    }

    [Fact]
    public void Ui_tags_are_raised_with_attributes()
    {
        var p = new Probe().Feed(Secure + "<IMAGE map.png url=http://x/ w=100 ISMAP><GAUGE hp max=maxhp caption='HP' color=red>" +
                                 "<STAT sp maxsp Mana><FRAME Status Open title='Status' floating><RELOCATE mud.example 4000><USER><PASSWORD>\n");
        Assert.Equal(["IMAGE", "GAUGE", "STAT", "FRAME", "RELOCATE", "USER", "PASSWORD"], p.Tags.Select(t => t.Tag));
        Assert.Equal("map.png", p.Tags[0]["fname"]);
        Assert.True(p.Tags[0].HasFlag("ismap"));
        Assert.Equal("hp", p.Tags[1]["entity"]);
        Assert.Equal("maxhp", p.Tags[1]["max"]);
        Assert.Equal("Mana", p.Tags[2]["caption"]);
        Assert.Equal("Open", p.Tags[3]["action"]);
        Assert.True(p.Tags[3].HasFlag("floating"));
        Assert.Equal("4000", p.Tags[4]["port"]);
        // The image is in the text (drawn inline); the other tags leave nothing.
        Assert.Equal(InlineImage.Placeholder.ToString(), Assert.Single(p.Lines).Text);
    }

    [Fact]
    public void Image_is_an_inline_run_with_its_attributes()
    {
        var p = new Probe();
        var line = p.Line(Secure + "A map: <IMAGE castle.png URL=\"http://mud.example/img/\" T=maps W=64 H=48 HSPACE=2 VSPACE=3 ALIGN=Middle ISMAP> there");
        var at = line.Text.IndexOf(InlineImage.Placeholder);
        Assert.Equal("A map: ￼ there", line.Text);
        var image = line.StyleAt(at).Image!;
        Assert.Equal(new InlineImage("castle.png", "http://mud.example/img/", "maps")
            { Width = 64, Height = 48, HSpace = 2, VSpace = 3, Align = "middle", IsMap = true }, image);
        Assert.Null(line.StyleAt(0).Image);
        Assert.Null(line.StyleAt(at + 1).Image);

        // Inside a link the image is the link; a deferred link's command leaves the image out.
        var link = p.Line(Secure + "<SEND><IMAGE door.png>open door</SEND>");
        Assert.NotNull(link.StyleAt(0).Image);
        Assert.NotNull(link.StyleAt(0).Link);
        Assert.Equal(["open door"], LinkOf(link, "open").Commands);

        // No file and no URL: nothing.
        Assert.Equal("x", p.Line(Secure + "<IMAGE>x").Text);
        // Not in open mode (IMAGE is a secure tag).
        Assert.DoesNotContain(InlineImage.Placeholder, p.Line("<IMAGE a.png>").Text);
    }

    [Fact]
    public void Image_HMax_sets_the_max_height_cap()
    {
        var p = new Probe();
        var line = p.Line(Secure + "<IMAGE pic.png hmax=200>");
        var image = line.StyleAt(line.Text.IndexOf(InlineImage.Placeholder)).Image!;
        Assert.Equal(200, image.MaxHeight);
        Assert.Null(image.Width);
        Assert.Null(image.Height);
    }

    [Fact]
    public void BypassPkuxkxImage_drops_a_fullme_zmud_image_at_its_position()
    {
        const string tag = "<IMAGE fname=XXXXX, url='http://fullme.pkuxkx.net/zmud/', W=500, H=100 align=left>";
        var line = new Probe(new MxpOptions { BypassPkuxkxImage = true }).Line(Secure + "before " + tag + " after");

        // The tag leaves no placeholder at all: the surrounding text closes up and nothing is drawn.
        Assert.Equal("before  after", line.Text);
        for (var i = 0; i < line.Text.Length; i++) Assert.Null(line.StyleAt(i).Image);
    }

    [Fact]
    public void BypassPkuxkxImage_off_shows_the_same_image()
    {
        const string tag = "<IMAGE fname=XXXXX, url='http://fullme.pkuxkx.net/zmud/', W=500, H=100 align=left>";
        var line = new Probe().Line(Secure + "before " + tag + " after");
        var at = line.Text.IndexOf(InlineImage.Placeholder);
        Assert.Equal("before " + InlineImage.Placeholder + " after", line.Text);
        Assert.Equal("http://fullme.pkuxkx.net/zmud/", line.StyleAt(at).Image!.Url);
    }

    [Theory]
    [InlineData("http://fullme.pkuxkx.net/b2evo_captcha_tmp123.jpg")] // what #PKU_FULLME injects
    [InlineData("http://fullme.pkuxkx.net/robot.php?filename=123")]
    [InlineData("http://zmud.example.com/pictures/")]
    [InlineData("http://mud.example.com/img/")]
    public void BypassPkuxkxImage_keeps_images_that_do_not_match_both_parts(string url)
    {
        var line = new Probe(new MxpOptions { BypassPkuxkxImage = true })
            .Line(Secure + $"<IMAGE fname=a.png url=\"{url}\">");
        Assert.Contains(InlineImage.Placeholder, line.Text);
    }

    [Fact]
    public void BypassPkuxkxImage_matches_the_url_case_insensitively()
    {
        var line = new Probe(new MxpOptions { BypassPkuxkxImage = true })
            .Line(Secure + "before<IMAGE url=\"HTTP://FULLME.PKUXKX.NET/ZMUD/captcha.jpg\">after");
        Assert.Equal("beforeafter", line.Text);
    }

    [Fact]
    public void An_image_map_in_a_send_link_appends_the_click_coordinates()
    {
        // MXP: "<SEND href="go"><IMAGE map.gif ISMAP></SEND>": a click at 10,20 on the image sends "go?10,20".
        var p = new Probe();
        var line = p.Line(Secure + "<SEND href=\"go\"><IMAGE map.gif ISMAP></SEND>");
        var style = line.StyleAt(line.Text.IndexOf(InlineImage.Placeholder));
        Assert.True(style.Image!.IsMap);
        Assert.Equal(["go?10,20"], MxpLink.Parse(MxpLink.WithImageMapClick(style.Link!, 10, 20)).Commands);

        // Every command of a menu link; a URL gets the coordinates as an HTML image map's; other text is unchanged.
        var menu = MxpLink.ForSend(["look", "go"], ["Look", "Go"]).Format();
        var clicked = MxpLink.Parse(MxpLink.WithImageMapClick(menu, 3, 4));
        Assert.Equal(["look?3,4", "go?3,4"], clicked.Commands);
        Assert.Equal(["Look", "Go"], clicked.Hints);
        Assert.Equal("http://mud.example/map?3,4", MxpLink.Parse(MxpLink.WithImageMapClick(MxpLink.ForUrl("http://mud.example/map").Format(), 3, 4)).Url);
        Assert.Equal("http://x/y?3,4", MxpLink.WithImageMapClick("http://x/y", 3, 4));
    }

    [Fact]
    public void Dest_sends_text_to_a_window_without_losing_it()
    {
        var p = new Probe().Feed(Secure + "Main <DEST Tells>Bob tells you hi</DEST>text\n");
        Assert.Equal(["Main text"], p.Texts);
        var (window, line) = Assert.Single(p.Windows);
        Assert.Equal("Tells", window);
        Assert.Equal("Bob tells you hi", line.Text);
        Assert.Equal("DEST", p.Tags.Single().Tag);
    }

    [Fact]
    public void Dest_spanning_lines()
    {
        var p = new Probe().Feed(Secure + "<DEST Log>one\n" + Secure + "two</DEST>\nmain\n");
        Assert.Equal(["one", "two"], p.Windows.Select(w => w.Line.Text));
        Assert.Equal(["main"], p.Texts);
    }

    [Fact]
    public void Mxp_off()
    {
        var p = new Probe().Feed(Secure + "<MXP OFF>\n");
        Assert.Equal(1, p.DisabledCount);
    }

    [Fact]
    public void Element_closed_events_for_mxp_triggers()
    {
        var p = new Probe().Feed(Secure + "<send href=look>the <b>room</b></send>\n");
        Assert.Equal(["B", "SEND"], p.Closed.Select(c => c.Name));
        Assert.Equal("room", p.Closed[0].Text);
        Assert.Equal("the room", p.Closed[1].Text);
        Assert.Equal("look", p.Closed[1].Attributes["href"]);
    }

    // ------------------------------------------------------------------ layout tags

    [Fact]
    public void Br_nobr_sbr_p_and_hr()
    {
        var p = new Probe();
        p.Feed("a<br>b\n");
        Assert.Equal(["a", "b"], p.Texts);

        p.Lines.Clear();
        p.Feed("joined<nobr>\ntogether\n");
        Assert.Equal(["joinedtogether"], p.Texts);

        p.Lines.Clear();
        p.Feed("x<sbr>y\n");
        Assert.Equal(["x y"], p.Texts);

        p.Lines.Clear();
        p.Feed("<p>one\ntwo\nthree</p>after\n");
        Assert.Equal(["one two three", "after"], p.Texts);

        p.Lines.Clear();
        p.Feed(Secure + "above<hr>below\n");
        Assert.Equal(["above", new string('─', 40), "below"], p.Texts);
    }

    [Fact]
    public void Headings_small_and_tt()
    {
        var line = new Probe().Line(Secure + "<h1>Title</h1> <small>s</small><tt>t</tt>");
        Assert.Equal("Title st", line.Text);
        Assert.True(StyleOf(line, "Title").Has(TextAttributes.Bold));
    }

    // ------------------------------------------------------------------ robustness

    [Theory]
    [InlineData("<100hp 50m>")]
    [InlineData("a < b > c")]
    [InlineData("<foo>unknown</foo>")]
    [InlineData("<b attr='unterminated>text")]
    [InlineData("<>")]
    [InlineData("<1a>")]
    [InlineData("x <")]
    [InlineData("<b =>ok")]
    [InlineData("<</b>")]
    public void Malformed_or_unknown_tags_never_lose_text(string text)
    {
        var line = new Probe().Line(text);
        var expected = text switch
        {
            "<b =>ok" => "ok",
            "<</b>" => "<",
            _ => text,
        };
        Assert.Equal(expected, line.Text);
    }

    [Fact]
    public void Unterminated_tag_is_shown_at_the_end_of_the_line()
    {
        var p = new Probe().Feed(Secure + "hp <send href='x\nnext\n");
        Assert.Equal(["hp <send href='x", "next"], p.Texts);
    }

    [Fact]
    public void Overlong_tag_is_shown_as_text()
    {
        var p = new Probe(new MxpOptions { MaxTagLength = 10 }).Feed("<color " + new string('x', 20) + ">\n");
        Assert.Equal("<color " + new string('x', 20) + ">", p.Texts[0]);
    }

    [Fact]
    public void Comments_are_removed()
    {
        Assert.Equal("ab", new Probe().Line("a<!-- a <b> comment -->b").Text);
    }

    [Fact]
    public void Closing_a_secure_element_needs_secure_mode()
    {
        var p = new Probe().Feed(Secure + "<send>x\n</send>y\n");
        Assert.Equal("</send>y", p.Texts[1]);
    }

    [Fact]
    public void Xml_style_empty_tags_are_accepted()
    {
        Assert.Equal(["a", "b"], new Probe().Feed("a<br/>b\n").Texts);
    }

    [Fact]
    public void Reset_forgets_definitions()
    {
        var p = new Probe().Feed(Secure + "<!ENTITY x 1><!ELEMENT y '<b>'>\n");
        Assert.NotEmpty(p.Mxp.Entities);
        p.Mxp.Reset();
        Assert.Empty(p.Mxp.Entities);
        Assert.Empty(p.Mxp.ElementNames);
    }

    [Fact]
    public void Colour_names()
    {
        Assert.True(MxpColors.TryParse("DarkSlateGray", out var c));
        Assert.Equal(RgbColor.FromHex("#2F4F4F"), c);
        Assert.True(MxpColors.TryParse("#abc", out c));
        Assert.Equal(RgbColor.FromHex("#AABBCC"), c);
        Assert.False(MxpColors.TryParse("#12", out _));
        Assert.False(MxpColors.TryParse("notacolour", out _));
        Assert.False(MxpColors.TryParse(null, out _));
    }

    // ------------------------------------------------------------------ loose MXP (no handshake / no secure mode)

    private const string LooseMarkup =
        "<H2>悦来客店 -</H2>\n" +
        "你可以看看(look):<send \"look paizi\" hint=\"paizi\">paizi</send>\n";

    [Fact]
    public void LooseMxp_interprets_secure_tags_without_a_handshake()
    {
        var p = new Probe(new MxpOptions { Loose = true }).Feed(LooseMarkup);
        // The heading keeps its text but loses the literal tags; the <send> becomes a clickable link.
        Assert.Equal("悦来客店 -", p.Texts[0]);
        Assert.Equal("你可以看看(look):paizi", p.Texts[1]);
        var link = LinkOf(p.Lines[1], "paizi");
        Assert.Equal("look paizi", Assert.Single(link.Commands));
        Assert.Equal("paizi", Assert.Single(link.Hints));
    }

    [Fact]
    public void LooseMxp_off_shows_the_same_tags_literally()
    {
        var p = new Probe().Feed(LooseMarkup);
        Assert.Equal("<H2>悦来客店 -</H2>", p.Texts[0]);
        Assert.Equal("你可以看看(look):<send \"look paizi\" hint=\"paizi\">paizi</send>", p.Texts[1]);
        Assert.Null(p.Lines[1].StyleAt(p.Lines[1].Text.IndexOf("paizi", StringComparison.Ordinal)).Link);
    }
}

public class MspParserTests
{
    [Fact]
    public void Extracts_sound_and_music_with_parameters()
    {
        var found = MspParser.Extract("x !!SOUND(weather/rain.wav V=80 L=-1 P=10 T=weather U=http://s/) y !!music(Off)");
        Assert.Equal(2, found.Count);
        Assert.Equal(new MediaRequest(MediaKind.Sound, "weather/rain.wav", 80, -1, 10, true, "weather", "http://s/"), found[0].Request);
        Assert.Equal(2, found[0].Start);
        Assert.True(found[1].Request.IsStop);
        Assert.Equal(MediaKind.Music, found[1].Request.Kind);
    }

    [Fact]
    public void Defaults_and_clamping()
    {
        var r = MspParser.Extract("!!SOUND(a.wav V=500 P=-3)").Single().Request;
        Assert.Equal(100, r.Volume);
        Assert.Equal(0, r.Priority);
        Assert.Equal(1, r.Repeats);
        Assert.Null(r.Type);
    }

    [Fact]
    public void Ignores_text_without_triggers()
    {
        Assert.False(MspParser.MayContain("plain"));
        Assert.Empty(MspParser.Extract("!! nothing here !!SOUND()"));
    }
}
