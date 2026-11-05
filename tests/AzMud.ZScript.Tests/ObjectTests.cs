using AzMud.Core.Model;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Tests;

/// <summary>The script object model (cMUD's COM syntax) on a test object: properties, methods, #CALL, #COM, %comget/%comset.</summary>
public sealed class ObjectTests : ScriptTestBase
{
    /// <summary>A message-like object: Subject/Count properties, an Items(n) indexed property, Save and Add methods.</summary>
    private sealed class TestObject : ScriptObject
    {
        public string Subject = "hello";
        public int Saves;
        public ZRecord Tags = new();
        public TestObject? Child;

        public override string TypeName => "test";

        protected override bool TryGet(string member, IReadOnlyList<ZValue> args, out ZValue value)
        {
            value = ZValue.True;
            switch (member.ToLowerInvariant())
            {
                case "subject": value = Subject; return true;
                case "saves": value = Saves; return true;
                case "save": Saves++; return true;
                case "add": value = Arg(args, 0).AsInteger() + Arg(args, 1).AsInteger(); return true;
                case "items": value = "item" + Arg(args, 0).AsString(); return true;
                case "tags": value = ZValue.FromRecord(Tags.Clone()); return true;
                case "child": value = Child is null ? ZValue.Null : ZValue.FromObject(Child); return true;
            }
            return false;
        }

        protected override bool TrySet(string member, IReadOnlyList<ZValue> args, ZValue value)
        {
            switch (member.ToLowerInvariant())
            {
                case "subject": Subject = value.AsString(); return true;
                case "tags": Tags = value.AsRecord().Clone(); return true;
            }
            return false;
        }
    }

    private readonly TestObject _msg = new() { Child = new TestObject { Subject = "inner" } };

    public ObjectTests() => Engine.SetVariable("Msg", ZValue.FromObject(_msg));

    [Fact]
    public void PropertiesAndMethods()
    {
        Assert.Equal("hello", EvalText("@Msg.Subject"));
        Assert.Equal("5", EvalText("@Msg.Add(2,3)"));
        Assert.Equal("item1", EvalText("@Msg.Items(1)"));
        Assert.Equal("inner", EvalText("@Msg.Child.Subject"));
        Run("#SHOW Subject: @Msg.Subject");
        Assert.Equal(["Subject: hello"], Host.Shown);
        AssertNoErrors();
    }

    [Fact]
    public void MethodsWithoutParenthesesAndCall()
    {
        // cMUD #CALL example: #CALL @Msg.Save; methods may be called without parentheses.
        Run("#CALL @Msg.Save;#CALL @Msg.Save()");
        Assert.Equal(2, _msg.Saves);
        Run("#COM Msg Save");
        Assert.Equal(3, _msg.Saves);
        AssertNoErrors();
    }

    [Fact]
    public void AssigningProperties()
    {
        // cMUD #COM example: #VAR Msg.Subject "This is a test".
        Run("#VAR Msg.Subject \"This is a test\"");
        Assert.Equal("This is a test", _msg.Subject);
        Run("Msg.Subject = changed");
        Assert.Equal("changed", _msg.Subject);
        Run("Msg.Child.Subject = deep");
        Assert.Equal("deep", _msg.Child!.Subject);
        // A record property: the member is changed, then the property is written back.
        Run("Msg.Tags.color = red;#VAR Msg.Tags.size big");
        Assert.Equal("red", _msg.Tags["color"].AsString());
        Assert.Equal("big", _msg.Tags["size"].AsString());
        Assert.Equal("red", EvalText("@Msg.Tags.color"));
        AssertNoErrors();
    }

    [Fact]
    public void ComGetAndComSet()
    {
        // cMUD %comset example: #CALL %comset(Msg,"Subject","This is a test").
        Run("#CALL %comset(Msg,\"Subject\",\"This is a test\")");
        Assert.Equal("This is a test", _msg.Subject);
        Assert.Equal("This is a test", EvalText("%comget(Msg,\"Subject\")"));
        Assert.Equal("7", EvalText("%comget(Msg,\"Add\",3,4)"));
        // Nested objects: %comget(%comget(...),"Subject").
        Assert.Equal("inner", EvalText("%comget(%comget(Msg,\"Child\"),\"Subject\")"));
        Run("#VAR Inner %comget(Msg, \"Child\");#VAR N @Inner.Subject");
        Assert.Equal("inner", Var("N"));
        AssertNoErrors();
    }

    [Fact]
    public void VariablesHoldingObjects()
    {
        Assert.Equal("com", EvalText("%vartype(Msg)"));
        Assert.Equal(VariableType.ComObject, Profile.All<Variable>().Single(v => v.Name == "Msg").Type);
        // Assigning a value releases the object (cMUD: #VAR Outlook "").
        Run("#VAR Msg \"\"");
        Assert.Equal("", Var("Msg"));
        Assert.NotEqual("com", EvalText("%vartype(Msg)"));
    }

    [Fact]
    public void LocalsHoldingObjects()
    {
        Run("$m = @Msg;$m.Subject = local;#SHOW @Msg.Subject $m.Subject");
        Assert.Equal(["local local"], Host.Shown);
        AssertNoErrors();
    }

    [Fact]
    public void UnknownMembersAreErrors()
    {
        Run("#SHOW @Msg.Nope");
        Assert.Contains(Host.Errors, e => e.Contains("no property or method \"Nope\""));
    }

    [Fact]
    public void WindowsComIsNotApplicable()
    {
        Run("#VAR Outlook %comcreate(\"Outlook.Application\")");
        Assert.Contains(Host.Errors, e => e.Contains("%comcreate is not supported on this platform"));
        Run("#VAR Word %comactive(\"Word.Application\")");
        Assert.Contains(Host.Errors, e => e.Contains("%comactive is not supported on this platform"));
    }

    [Fact]
    public void RecordDotNotationIsUnchanged()
    {
        Run("#VAR rec {name=Zugg|hp=100}");
        Assert.Equal("Zugg", EvalText("@rec.name"));
        Run("rec.hp = 50");
        Assert.Equal("50", EvalText("@rec.hp"));
        // Parentheses after a field stay text; a key on a plain value is "" (cMUD 3.34).
        Run("#VAR who Bob;#SHOW @rec.name(s) @who.How are you");
        Assert.Equal(["Zugg(s)  are you"], Host.Shown);
        AssertNoErrors();
    }

    [Fact]
    public void AmpersandAndRecordNumbersAreTextWithoutADatabase()
    {
        // & inside a word is text (cMUD 3.34 reads &D as a field even there: a compatibility switch); text sent to the MUD
        // keeps &xxx.
        Run("#SHOW R&D @20.Hit a&&b");
        Assert.Equal(["R&D @20.Hit a&&b"], Host.Shown);
        Run("say tom &jerry");
        Assert.Equal(["say tom &jerry"], Host.Sent);
        Assert.Equal("1", EvalText("1 && 1"));
        AssertNoErrors();
    }
}
