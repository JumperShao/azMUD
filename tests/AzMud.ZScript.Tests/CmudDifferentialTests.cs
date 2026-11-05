using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Text;

namespace AzMud.ZScript.Tests;

/// <summary>
/// Behaviour seen in the real cMUD 3.34 when the same zScript ran through cMUD and azMUD side by side (2026-10-17). Each
/// test names what cMUD did; docs/reference marks these points as verified.
/// </summary>
public sealed class CmudDifferentialTests : ScriptTestBase
{
    /// <summary>Turns on cMUD Compatibility switches: the behaviour these tests check is cMUD 3.34's bug.</summary>
    private void Cmud(params string[] ids)
    {
        foreach (var id in ids) Profile.Options["pref." + id] = "1";
    }

    [Fact]
    public void An_underscore_after_a_separator_starts_a_statement()
    {
        // `_` is punctuation to Unicode but starts a name: not a smiley.
        Run("k = 1;_k = 3");
        Assert.Equal("1", Var("k"));
        Assert.Equal("3", Var("_k"));
    }

    [Fact]
    public void Exec_of_a_braced_command_keeps_its_inner_braces()
    {
        Run("#EXEC {#VAR v {two words}}");
        Assert.Equal("two words", Var("v"));
        SetVar("w", "x");
        Run("#EXEC {#VAR v2 {@w y}}");
        Assert.Equal("x y", Var("v2"));
    }

    [Fact]
    public void Reversedir_gives_the_reverse_direction_command()
    {
        Assert.Equal("sw", EvalText("%reversedir(ne)"));
        Assert.Equal("se", EvalText("%reversedir(nw)"));
        Assert.Equal("d", EvalText("%reversedir(u)"));
        Assert.Equal("s", EvalText("%reversedir(north)"));
    }

    [Fact]
    public void Wildcards_work_inside_a_trigger_range()
    {
        Run("#TRIGGER {^PT1 ([%w ]) end$} {got = %1}");
        Host.ReceiveLine("PT1 ab cd end");
        Assert.Equal("ab cd", Var("got"));
    }

    [Fact]
    public void Database_functions_without_a_database_give_empty_and_the_line_goes_on()
    {
        Run("#SAY [%find(b,\"a|b\")] [%numrec()];#SAY after");
        Assert.Equal(["[] []", "after"], Host.Echoes);
    }

    [Fact]
    public void Var_takes_extra_words_as_the_default_and_class()
    {
        Run("zr = old;#VAR zr 1 and 0");
        Assert.Equal("1", Var("zr"));
        Run("#VAR zr2 hello world foo");
        Assert.Equal("hello", Var("zr2"));
        Assert.Equal("1", EvalText("%class(foo)"));
    }

    [Fact]
    public void Pathexpand_keeps_a_later_leading_command()
    {
        Assert.Equal("n|n|n|.(port aylor)|e|e", EvalText("%pathexpand(.3n;.(port aylor)2e)"));
        Assert.Equal("n|n|n|e|e", EvalText("%pathexpand(.3n2e)"));
        // Walking such a path sends the command, not the text.
        Input(".2n;.(port aylor)e");
        Assert.Equal(["n", "n", "port aylor", "e"], Host.Sent);
    }

    [Fact]
    public void Path_functions_start_with_the_speedwalk_character()
    {
        Assert.Equal(".2n", EvalText("%pathcompress(n|n)"));
        Assert.Equal(".2ne", EvalText("%pathcompress(\"n|n|e\")"));
        Assert.Equal(".2w3s", EvalText("%pathreverse(.3n2e)"));
    }

    [Fact]
    public void Roomexit_lists_unlinked_exits()
    {
        var map = new FakeMap();
        map.AddRoom(1, "Beach", (Direction.North, "n", 2), (Direction.East, "e", -1), (Direction.South, "s", -2));
        map.AddRoom(2, "Dunes", (Direction.South, "s", 1));
        map.CurrentRoomId = 1;
        Host.FakeMap = map;
        Assert.Equal("n|e|s", EvalText("%roomexit(1)"));
    }

    [Fact]
    public void Variables_holding_numbers_are_numbers_but_quoted_literals_are_text()
    {
        Run("zn = \"5\"");
        Assert.Equal("6", EvalText("@zn+1"));
        Assert.Equal("1", EvalText("@zn = 5"));
        Assert.Equal("0", EvalText("@zn > 10"));
        Assert.Equal("51", EvalText("\"5\"+1"));
        Run("zn = 5");
        Assert.Equal("1", EvalText("@zn > \"10\"")); // text: "5" > "10"
        Run("#IF (\"0\") {#SAY true} {#SAY false}");
        Assert.Equal("false", Host.Echoes.Last());
    }

    [Fact]
    public void Text_comparison_is_case_sensitive_in_conditions()
    {
        Cmud(ZScriptEngine.CmudBugs.CaseCompare);
        Run("#VAR v1 hello");
        Run("#IF (@v1 = HELLO) {#SAY then} {#SAY else}");
        Assert.Equal("else", Host.Echoes.Last());
        Run("#IF (@v1 = hello) {#SAY then} {#SAY else}");
        Assert.Equal("then", Host.Echoes.Last());
    }

    [Fact]
    public void Xor_binds_tighter_than_and_and_or()
    {
        Assert.Equal("0", EvalText("1 xor 0 and 0"));
        Assert.Equal("1", EvalText("1 or 1 xor 1"));
        Assert.Equal("1", EvalText("1 xor (0 and 0)"));
    }

    [Fact]
    public void Unquoted_function_arguments_lose_their_spaces_except_in_a_bare_command_argument()
    {
        Assert.Equal("AB", EvalText("%upper(a b)"));
        Assert.Equal("Helloworld", EvalText("%proper(hELLO wORLD)"));
        Assert.Equal("ab", EvalText("%quote(a b)"));
        Assert.Equal("A B", EvalText("%upper(\"a b\")"));
        Assert.Equal("A B", EvalText("%upper({a b})"));
        Run("#SAY {[%upper(a b)] [%len(a b)] [%concat(a b,c)]}");
        Assert.Equal("[AB] [2] [abc]", Host.Echoes.Last());
        Run("zr = %upper(a b)");
        Assert.Equal("AB", Var("zr"));
        Run("zr = %additem(x,{kill orc|b c})");
        Assert.Equal("killorc|bc|x", Var("zr"));
        Run("#VAR zr %additem(x,{kill orc|b c})");
        Assert.Equal("kill orc|b c|x", Var("zr"));
        Run("#VAR zr %upper(a b)");
        Assert.Equal("A B", Var("zr"));
        Run("zv = \"a b\";zr = %upper(@zv)");
        Assert.Equal("A B", Var("zr"));
    }

    [Fact]
    public void String_and_number_functions_follow_cmud()
    {
        Assert.Equal("2", EvalText("%round(2.5)"));
        Assert.Equal("4", EvalText("%round(3.5)"));
        Assert.Equal("-2", EvalText("%round(-2.5)"));
        Assert.Equal("0", EvalText("%isnumber(1.5)"));
        Assert.Equal("1", EvalText("%isnumber(-3)"));
        Assert.Equal("1", EvalText("%isnumber(1e3)"));
        Cmud(ZScriptEngine.CmudBugs.StringQuirks);
        Assert.Equal("4", EvalText("%numwords(\"a b  c\")"));
        Assert.Equal("2", EvalText("%numwords(\" a b\")"));
        Assert.Equal("", EvalText("%word(\"a  b\",2)"));
        Assert.Equal("1", EvalText("%ends(\"Hello\",\"\")"));
        Assert.Equal("10|100|9", EvalText("%sort({10|9|100})"));
    }

    [Fact]
    public void Time_without_a_format_gives_the_full_day_name()
    {
        Assert.Matches(@"^(Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday) \w+ \d+, \d{4} \d+:\d\d:\d\d (am|pm)$", EvalText("%time()"));
    }

    [Fact]
    public void Trigger_zero_is_the_captured_text()
    {
        Run("#TRIGGER {^PT2 (*)$} {got = {[%0][%1]}}");
        Run("#TRIGGER {^PT3 here$} {got3 = {[%0]}}");
        Host.ReceiveLine("PT2 xy z");
        Assert.Equal("[xy z][xy z]", Var("got"));
        Host.ReceiveLine("PT3 here");
        Assert.Equal("[]", Var("got3"));
    }

    [Fact]
    public void Constants_are_folded_when_an_expression_compiles()
    {
        Cmud(ZScriptEngine.CmudBugs.FoldSums);
        Assert.Equal("abc3", EvalText("abc+1+2"));
        Assert.Equal("x6", EvalText("x+1+2+3"));
        Assert.Equal("1abc1", EvalText("1+abc+1"));
        Assert.Equal("3abc7", EvalText("1+2+abc+3+4"));
        Assert.Equal("abc7", EvalText("abc+1+2*3"));
        Run("zn = 5;zr = abc+@zn+1");
        Assert.Equal("abc51", Var("zr")); // a variable is not a constant
        Assert.Equal("-2", EvalText("abc+1-2")); // nor is anything folded across -
    }

    [Fact]
    public void And_and_or_give_the_left_side_when_it_decides()
    {
        Assert.Equal("abc", EvalText("abc or 0"));
        Assert.Equal("off", EvalText("off or no"));
        Assert.Equal("1", EvalText("0 or abc"));
        Assert.Equal("", EvalText("\"\" and 1"));
        Assert.Equal("1", EvalText("abc and def"));
        Assert.Equal("0", EvalText("0 and abc"));
        Assert.Equal("abc1", EvalText("(abc or 0)+1"));
    }

    [Fact]
    public void Conditions_test_the_whole_64_bit_integer()
    {
        // cMUD 3.34 tests only the low 32 bits (#IF (4294967296) is false there); azMUD deliberately does not copy that bug.
        Run("#IF (4294967296) {r1 = T} {r1 = F};#IF (4294967297) {r2 = T} {r2 = F};#IF (8589934592.0) {r3 = T} {r3 = F}");
        Run("zn = 4294967296;#IF (@zn) {r4 = T} {r4 = F};#IF (\"9223372036854775807\") {r5 = T} {r5 = F};#IF (0) {r6 = T} {r6 = F}");
        Assert.Equal("T|T|T|T|T|F", string.Join("|", new[] { "r1", "r2", "r3", "r4", "r5", "r6" }.Select(Var)));
        Assert.Equal("a", EvalText("%if(4294967296,a,b)"));
        Assert.Equal("1", EvalText("4294967296 and 1"));
        Assert.Equal("4294967296", EvalText("4294967296 or 0"));
        Assert.Equal("0", EvalText("!4294967296"));
        Assert.Equal("1", EvalText("!0"));
        Run("zn = 0;#WHILE (@zn < 4294967298) {zn = @zn + 4294967296}");
        Assert.Equal("8589934592", Var("zn"));
    }

    [Fact]
    public void Single_ampersand_and_bar_are_logical_in_conditions_only()
    {
        Run("#IF (1 & 0) {r1 = T} {r1 = F};#IF (0 | 1) {r2 = T} {r2 = F};#IF (@nosuch & 1) {r3 = T} {r3 = F}");
        Assert.Equal("F|T|F", Var("r1") + "|" + Var("r2") + "|" + Var("r3"));
        Run("zn = 0;#WHILE (@zn < 2 & 1) {#ADD zn 1}");
        Assert.Equal("2", Var("zn"));
        Run("zr = (1 & 0)");
        Assert.Equal("1 & 0", Var("zr"));
        Cmud(ZScriptEngine.CmudBugs.BarSpace);
        Run("zr = a b | c d | e");
        Assert.Equal("a b| c d | e", Var("zr"));
        AssertNoErrors();
    }

    [Fact]
    public void Odd_values_that_cmud_reads_as_text()
    {
        Run("zr = abc-def");
        Assert.Equal("abc-def", Var("zr"));
        Run("zr = a-1");
        Assert.Equal("a-1", Var("zr"));
        Run("zr = .5+.5");
        Assert.Equal(".5+.5", Var("zr"));
        Assert.Equal("1", EvalText("2*.5"));
        Cmud(ZScriptEngine.CmudBugs.TextSubtract, ZScriptEngine.CmudBugs.DivideByZero);
        Assert.Equal("0", EvalText("5-abc"));
        Run("zv = abc;zr = @zv-5");
        Assert.Equal("-5", Var("zr"));
        Assert.Equal("0", EvalText("7-\"2\""));
        Run("zr = 5/0");
        Assert.Equal("0", Var("zr"));
        AssertNoErrors();
    }

    [Fact]
    public void A_line_that_does_not_compile_does_not_run()
    {
        Run("#say before;zr = %nosuchfn(1);#say after");
        Run("#say before;#NOSUCHCMD x;#say after");
        Run("#say before;zr = abc !x;#say after");
        Run("#IF (.5) {#say dot}");
        Assert.Empty(Host.Echoes);
        Assert.Equal(4, Host.Errors.Count(e => e.Contains("not run")));
        // #ALIAS with such a body creates nothing.
        Run("#ALIAS zzbad {#say ran;zr = %nosuch(1)}");
        Assert.Empty(Profile.All<Alias>());
        // An unterminated quote is not an error, and ~ is plain text inside quotes.
        Run("zr = \"a~\"b\"");
        Assert.Equal("a~b\"", Var("zr"));
        Run("zr = \"x~@y\"");
        Assert.Equal("x~@y", Var("zr"));
    }

    [Fact]
    public void Text_keeps_double_percent_and_reads_ampersand_fields()
    {
        Assert.Equal("50% off %%% 100% %%v1", EchoOf("#say 50% off %%% 100% %%v1"));
        Cmud(ZScriptEngine.CmudBugs.AmpersandFields);
        Assert.Equal("R a&", EchoOf("#say R&D a&&b"));
        Run("zr = R&D");
        Assert.Equal("R", Var("zr"));
        Input("say tom &jerry");
        Assert.Equal(["say tom &jerry"], Host.Sent); // MUD text keeps &xxx
    }

    [Fact]
    public void Keys_methods_and_the_record_and_field_without_a_database()
    {
        Run("zv = hi");
        Assert.Equal("", EvalText("@zv.x"));
        Assert.Equal(".x", EvalText("@nochans.x"));
        Assert.Equal(".Add", EvalText("@nomsg.Add(2,3)"));
        Assert.Equal(".Num", EvalText("%rec.Num"));
        Assert.Equal("", EvalText("&Name"));
        Assert.Equal("1.corpse", EchoOf("#LOOP 1 {#say %{i}.corpse}"));
    }

    [Fact]
    public void Functions_that_answer_as_cmud_does()
    {
        Cmud(ZScriptEngine.CmudBugs.StringQuirks);
        Assert.Equal("4294967295|4294967023|287|255", EvalText("%concat(%hexnum(g),\"|\",%hexnum(xyz),\"|\",%hexnum(12g),\"|\",%hexnum(ff))"));
        Assert.Equal("   2A", EvalText("%format(\"&5x\",42)"));
        Assert.Equal("7 ", EvalText("%format(\"&d &\",7)"));
        Assert.Equal("", EvalText("%format(\"a & b\")"));
        Assert.Equal("15", EvalText("%bitshift(-1,-60)"));
        Assert.Equal("-1", EvalText("%priority(nosuch)"));
        Assert.Equal("-1", EvalText("%class(nosuch)"));
        Assert.Equal("", EvalText("%class(nosuch,window)"));
        Assert.Equal("", EvalText("%tick"));
        Assert.Equal("", EvalText("%btnenable(99)"));
        Assert.Equal("0", EvalText("%handle(main)"));
        Assert.Equal("0", EvalText("%sessionnum"));
        Assert.Equal("", EvalText("%sum(1|2|3)"));
        Assert.Equal("0.333332985639572", EvalText("%norm(1.0/3.0)"));
        Assert.Equal("Race=Dwarf", EvalText("%item(\"Name=Zugg|Race=Dwarf\",2)"));
        Assert.Equal("", EvalText("%pathreverse(2fb)"));
        Assert.Equal(".3s", EvalText("%pathreverse(3nx)"));
        Assert.Equal(".w;.(open)3s", EvalText("%pathreverse(3n(open)e)"));
        Assert.Equal("", EvalText("%filesize(3)"));
        Run("zv = hi;zr = %literal(@zv)");
        Assert.Equal("hi", Var("zr"));
        Assert.Equal("[@zv]", EchoOf("#say {[%literal(@zv)]}"));
        Run("zh = 5;zr = %expand(\"v <@zh> [@zh+1] @zh\",-1)");
        Assert.Equal("v <5> [5+1] 5", Var("zr"));
    }

    [Fact]
    public void Map_functions_give_empty_with_no_map()
    {
        foreach (var call in new[] { "%roomnum()", "%numrooms()", "%numzones", "%zonenum()", "%walkactive()", "%walkconfirm()", "%roomlink(1,n)", "%portal(home)", "%roommode()", "%parsemode(1)" })
            Assert.Equal("", EvalText(call));
        Assert.Equal("n|n", EvalText("%pathexpand(2n)")); // the path functions need no map
    }

    [Fact]
    public void A_name_is_found_in_the_root_class_then_in_the_last_class_created()
    {
        Run("#VAR zq 5;#VAR zq 1 x newcls1");
        Assert.Equal("5", EvalText("@zq"));
        Run("#CLASS zcl3;#VAR zq3 3;#CLASS 0;#VAR zq3 4 x zcl4");
        Assert.Equal("4", EvalText("@zq3"));
        Assert.Equal("3", EvalText("@zcl3/zq3"));
    }

    [Fact]
    public void Var_with_an_operator_for_its_default_does_not_compile()
    {
        Run("#VAR zq4 1 > 9;#VAR zq5 1 && 2");
        Assert.Equal("1|1", Var("zq4") + "|" + Var("zq5"));
        Run("#VAR zq6 1 = 2;#SAY ran");
        Run("#VAR zq7 not 1;#SAY ran");
        Run("#VAR zq8 0 || 3;#SAY ran");
        Assert.Empty(Host.Echoes);
        Assert.Equal("", Var("zq6") + Var("zq7") + Var("zq8"));
    }

    [Fact]
    public void A_profile_can_opt_in_to_cmuds_32_bit_condition_test()
    {
        Profile.Options["pref." + ZScriptEngine.CmudBugs.Truth32] = "1";
        Run("#IF (4294967296) {r1 = T} {r1 = F};#IF (4294967297) {r2 = T} {r2 = F};#IF (8589934592.0) {r3 = T} {r3 = F}");
        Assert.Equal("F|T|T", Var("r1") + "|" + Var("r2") + "|" + Var("r3"));
        Assert.Equal("b", EvalText("%if(4294967296,a,b)"));
        Assert.Equal("4294967296", EvalText("4294967296 and 1"));
        Assert.Equal("0", EvalText("!4294967296")); // NOT sees the whole number in cMUD too
        Profile.Options["pref." + ZScriptEngine.CmudBugs.Truth32] = "0";
        Assert.Equal("a", EvalText("%if(4294967296,a,b)"));
    }

    [Fact]
    public void A_profile_can_opt_in_to_cmuds_package_only_double_slash_paths()
    {
        Run("#VAR zq 1 x newcls1");
        Assert.Equal("1", EvalText("@//newcls1/zq"));
        Profile.Options["pref." + ZScriptEngine.CmudBugs.PackagePaths] = "1";
        Assert.Equal("", EvalText("@//newcls1/zq"));
        Profile.Root.Add(new ClassFolder { Name = "Lib", ObjectType = ClassObjectType.Module });
        Run("#VAR libvar 7 x Lib");
        Assert.Equal("7", EvalText("@//Lib/libvar"));
    }

    [Fact]
    public void A_profile_can_opt_in_to_cmuds_iskey_hash_order()
    {
        Assert.Equal("2", EvalText("%iskey(\"Name=Zugg|Level=20\",level)"));
        Profile.Options["pref." + ZScriptEngine.CmudBugs.TableOrder] = "1";
        // cMUD 3.34 gave 1 and 2: its tables count along SuperObject's hash order.
        Assert.Equal("1", EvalText("%iskey(\"Name=Zugg|Level=20\",level)"));
        Assert.Equal("2", EvalText("%iskey(\"Name=Zugg|Level=20\",name)"));
        Assert.Equal("0", EvalText("%iskey(\"Name=Zugg|Level=20\",race)"));
    }

    [Fact]
    public void A_profile_can_opt_in_to_cmuds_big_number_arithmetic()
    {
        Assert.Equal("9007199254740993", EvalText("9007199254740992+1"));
        Profile.Options["pref." + ZScriptEngine.CmudBugs.BigNumbers] = "1";
        Assert.Equal("9007199254740992", EvalText("9007199254740992+1"));
        Assert.Equal("1234567890123456", EvalText("1234567890123456*1"));
        Assert.Equal("1234567890123456600", EvalText("1234567890123456789*1"));
        Assert.Equal("0", EvalText("4294967296*4294967296"));
        Assert.Equal("5", EvalText("2+3"));
        Run("zb = 9007199254740992;#ADD zb 1");
        Assert.Equal("9007199254740992", Var("zb"));
    }

    [Fact]
    public void A_profile_can_opt_in_to_cmuds_list_aliasing()
    {
        Run("#ADDKEY wt hp 50;#SHOW {X|@wt.hp}");
        Assert.Equal("X|50", Host.Shown.Last());
        Assert.Equal("50", EvalText("@wt.hp"));
        Profile.Options["pref." + ZScriptEngine.CmudBugs.ListInPlace] = "1";
        Run("#SHOW {X|@wt.hp}");
        Assert.Equal("50|X", Host.Shown.Last());
        Assert.Equal("50|X", EvalText("@wt.hp"));
        Run("wl = {a|b};#SHOW {X|@wl.1}");
        Assert.Equal("\"a|X\"|b", Var("wl"));
        foreach (var cmd in new[] { "#SAY", "#ECHO", "#WRITE 1", "#VAR zw" })
        {
            Run("#ADDKEY wu hp 50;" + cmd + " {X|@wu.hp}");
            Assert.Equal("50|X", EvalText("@wu.hp"));
            Run("#UNVAR wu");
        }
        Run("#ADDKEY wv hp 50;zz = {@wv.hp|Q}");
        Assert.Equal("50|Q", Var("zz"));
    }

    [Fact]
    public void A_profile_can_opt_in_to_cmuds_reexpanded_function_results()
    {
        Run("zv = hi;zr = %upper(\"@zv\")");
        Assert.Equal("@ZV", Var("zr"));
        Profile.Options["pref." + ZScriptEngine.CmudBugs.ReexpandResults] = "1";
        Run("zr = %upper(\"@zv\");z2 = %concat(\"@zv\",\"x\");z3 = %upper(\"a@zv\");z4 = %left(\"@zv\",1);z5 = %upper(\"@zv \");#VAR z6 %upper(\"@zv\")");
        Assert.Equal("hi||Ahi|@|hi|hi", string.Join("|", Var("zr"), Var("z2"), Var("z3"), Var("z4"), Var("z5"), Var("z6")));
        Run("z7 = \"@zv\"");
        Assert.Equal("@zv", Var("z7"));
    }

    [Fact]
    public void Text_comparisons_ignore_case_unless_cmuds_switch_is_on()
    {
        Assert.Equal("1", EvalText("abc=ABC"));
        Assert.Equal("1", EvalText("\"a\"<\"B\""));
        Run("#SWITCH (Zugg) (zugg) {zs = yes} {zs = no}");
        Assert.Equal("yes", Var("zs"));
        Cmud(ZScriptEngine.CmudBugs.CaseCompare);
        Assert.Equal("0", EvalText("abc=ABC"));
        Assert.Equal("0", EvalText("\"a\"<\"B\""));
        Run("#SWITCH (Zugg) (zugg) {zs = yes} {zs = no}");
        Assert.Equal("no", Var("zs"));
    }

    [Fact]
    public void Text_after_a_minus_counts_as_zero_unless_cmuds_switch_is_on()
    {
        Assert.Equal("5", EvalText("5-abc"));
        Assert.Equal("7", EvalText("7-\"2\"")); // a quoted literal is text, so 0
        Run("zv = abc");
        Assert.Equal("-5", EvalText("@zv-5"));
        Cmud(ZScriptEngine.CmudBugs.TextSubtract);
        Assert.Equal("0", EvalText("5-abc"));
        Assert.Equal("0", EvalText("7-\"2\""));
        Assert.Equal("-5", EvalText("@zv-5"));
    }

    [Fact]
    public void Dividing_by_zero_is_an_error_unless_cmuds_switch_is_on()
    {
        Run("zd = 1;zd = %mod(5,0);zd = 2");
        Assert.Equal("1", Var("zd"));
        Run("zd = 5.0/0");
        Assert.Equal("1", Var("zd"));
        Assert.Equal(2, Host.Errors.Count(e => e.Contains("division by zero")));
        Cmud(ZScriptEngine.CmudBugs.DivideByZero);
        Run("zd = 5/0;ze = 5.0/0;zf = %mod(5,0)");
        Assert.Equal("0|0|0", Var("zd") + "|" + Var("ze") + "|" + Var("zf"));
    }

    [Fact]
    public void Sums_work_left_to_right_unless_cmuds_switch_is_on()
    {
        Assert.Equal("abc12", EvalText("abc+1+2"));
        Assert.Equal("3abc34", EvalText("1+2+abc+3+4"));
        Assert.Equal("7", EvalText("1+2+4"));
        Cmud(ZScriptEngine.CmudBugs.FoldSums);
        Assert.Equal("abc3", EvalText("abc+1+2"));
        Assert.Equal("3abc7", EvalText("1+2+abc+3+4"));
    }

    [Fact]
    public void The_space_before_a_bar_stays_unless_cmuds_switch_is_on()
    {
        Run("zr = a b | c d | e");
        Assert.Equal("a b | c d | e", Var("zr"));
        Cmud(ZScriptEngine.CmudBugs.BarSpace);
        Run("zr = a b | c d | e");
        Assert.Equal("a b| c d | e", Var("zr"));
    }

    [Fact]
    public void An_ampersand_inside_a_word_is_text_unless_cmuds_switch_is_on()
    {
        Assert.Equal("R&D a&&b", EchoOf("#say R&D a&&b"));
        Run("zr = R&D");
        Assert.Equal("R&D", Var("zr"));
        Assert.Equal("", EvalText("&Name")); // at the start of a word it is still a field
        Cmud(ZScriptEngine.CmudBugs.AmpersandFields);
        Run("zr = R&D");
        Assert.Equal("R", Var("zr"));
    }

    [Fact]
    public void String_functions_drop_cmuds_edge_cases_unless_its_switch_is_on()
    {
        Assert.Equal("1", EvalText("%begins(\"Hello\",\"\")"));
        Assert.Equal("3", EvalText("%numwords(\"a b  c\")"));
        Assert.Equal("b", EvalText("%word(\"a  b\",2)"));
        Assert.Equal("0|0|0|255|255", EvalText("%concat(%hexnum(g),\"|\",%hexnum(xyz),\"|\",%hexnum(12g),\"|\",%hexnum(ff),\"|\",%hexnum(0xff))"));
        Assert.Equal("005678", EvalText("%concat(\"00\",5678)"));
        Assert.Equal("3", EvalText("%numwords(\"a||b\",\"|\")")); // an explicit delimiter keeps empty words
        Cmud(ZScriptEngine.CmudBugs.StringQuirks);
        Assert.Equal("0", EvalText("%begins(\"Hello\",\"\")"));
        Assert.Equal("4", EvalText("%numwords(\"a b  c\")"));
        Assert.Equal("", EvalText("%word(\"a  b\",2)"));
        Assert.Equal("4294967295|4294967023|287|255", EvalText("%concat(%hexnum(g),\"|\",%hexnum(xyz),\"|\",%hexnum(12g),\"|\",%hexnum(ff))"));
        Assert.Equal("5678", EvalText("%concat(\"00\",5678)"));
    }

    [Fact]
    public void Stored_tables_keep_their_keys_in_hash_order_with_cmuds_switch()
    {
        Run("#ADDKEY kt name Zugg;#ADDKEY kt level 20");
        Assert.Equal("name=Zugg|level=20", Var("kt"));
        Cmud(ZScriptEngine.CmudBugs.TableOrder);
        Run("#ADDKEY ku name Zugg;#ADDKEY ku level 20");
        Assert.Equal("level=20|name=Zugg", Var("ku")); // as cMUD 3.34 showed it
        Assert.Equal("1", EvalText("%iskey(@ku,level)"));
    }

    [Fact]
    public void A_package_loaded_from_a_cmud_file_runs_with_every_cmud_bug()
    {
        var pkg = new ClassFolder { Name = "OldPkg", ObjectType = ClassObjectType.Module };
        pkg.SetExtension(ZScriptEngine.CmudBugs.PackageFileExtension, "old.pkg");
        Profile.Root.Add(pkg);
        var alias = new Alias { Name = "big", Script = "zb = 9007199254740992+1" };
        pkg.Add(alias);
        Engine.InvalidateCaches();
        Input("big");
        Assert.Equal("9007199254740992", Var("zb"));
        // Saved by azMUD: azMUD's behaviour, unless the package says otherwise.
        pkg.SetExtension(ZScriptEngine.CmudBugs.SavedExtension, "1");
        Input("big");
        Assert.Equal("9007199254740993", Var("zb"));
        pkg.SetExtension(ZScriptEngine.CmudBugs.ModeExtension, "cmud");
        Input("big");
        Assert.Equal("9007199254740992", Var("zb"));
        // Outside the package the profile's switches apply.
        Run("zc = 9007199254740992+1");
        Assert.Equal("9007199254740993", Var("zc"));
    }

    [Fact]
    public void Iskey_takes_a_variable_name_too()
    {
        Run("#ADDKEY kt name Zugg;#ADDKEY kt level 20");
        Assert.Equal("2", EvalText("%iskey(kt,level)"));
        Assert.Equal("2", EvalText("%iskey(@kt,level)"));
        Assert.Equal("0", EvalText("%iskey(kt,race)"));
    }

    [Fact]
    public void File_messages_and_the_last_line()
    {
        Host.Recent.Add(new StyledLine("shown") { IsLocal = true });
        Assert.Equal("shown", EvalText("%line"));
    }
}
