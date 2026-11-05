using AzMud.Core.Model;

namespace AzMud.ZScript.Runtime;

/// <summary>
/// A direct reference to a variable (<c>%ref(var)</c>): a variable holding it is another name for the referenced
/// variable. Reading it reads the referenced variable, and assigning to it changes the referenced variable
/// (<c>b = %ref(a); b = 999; #SHOW @a</c> shows 999). Like other objects it lives only in memory.
/// </summary>
internal sealed class VariableReference(Variable target) : ScriptObject
{
    public Variable Target { get; } = target;

    public override string TypeName => "reference";

    protected override bool TryGet(string member, IReadOnlyList<ZValue> args, out ZValue value)
    {
        value = ZValue.Null;
        return false;
    }

    /// <summary>The text form, as #VAR shows the relationship: <c>&lt;ref @a&gt;</c>.</summary>
    public override string ToString() => $"<ref @{Target.Name}>";
}
