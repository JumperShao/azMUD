using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.Lua;

/// <summary>
/// Connects the Lua <c>zs</c> object to the zScript engine, so that cMUD Lua scripts can run zScript
/// commands (<c>zs.cmd.name(...)</c>), functions (<c>zs.func.name(...)</c>), predefined variables
/// (<c>zs.sys.name</c>), user functions (<c>zs.execfunc</c>) and expressions.
/// </summary>
/// <remarks>
/// <para>All members are called on the session's script thread, from inside a running Lua script.</para>
/// <para>Names are passed in lower case, without the <c>#</c> / <c>%</c> prefix (e.g. <c>"additem"</c>).</para>
/// <para><b>Values</b> crossing the bridge (arguments and results) are plain .NET values: <see langword="null"/>,
/// <see cref="string"/>, <see cref="bool"/>, <see cref="long"/>, <see cref="double"/>, a list
/// (<see cref="IReadOnlyList{T}"/> of values, i.e. a cMUD string list) or a dictionary
/// (<see cref="IReadOnlyDictionary{TKey,TValue}"/> keyed by string, i.e. a cMUD record / database variable),
/// possibly nested. Results may use any <see cref="IEnumerable{T}"/> / <see cref="IDictionary{TKey,TValue}"/>
/// types. Use <see cref="ZScriptValues.ToText"/> if the implementation only deals in cMUD strings.</para>
/// <para>Throwing an exception from any member turns into a Lua error raised at the calling line of the script.</para>
/// </remarks>
public interface IZScriptBridge
{
    /// <summary>True if a zScript command called <paramref name="name"/> exists (e.g. <c>"message"</c> for <c>#MESSAGE</c>).</summary>
    bool HasCommand(string name);

    /// <summary>True if a built-in zScript function called <paramref name="name"/> exists (e.g. <c>"additem"</c> for <c>%additem</c>).</summary>
    bool HasFunction(string name);

    /// <summary>True if a predefined variable called <paramref name="name"/> exists (e.g. <c>"module"</c> for <c>%module</c>).</summary>
    bool HasSystemVariable(string name);

    /// <summary>
    /// Executes a zScript command with already-evaluated arguments (<c>zs.cmd.alias("test", "#show hi")</c>
    /// behaves like <c>#ALIAS {test} {#show hi}</c>). Arguments must not be re-expanded.
    /// </summary>
    /// <returns>
    /// For commands that create or change a setting (#ALIAS, #VAR, #ADDITEM, #TRIGGER, #ALARM, #EVENT, #PATH, #KEY,
    /// #BUTTON, #CLASS, #STATUS, ...), the affected setting, which is returned to Lua as a zScript object; otherwise null.
    /// </returns>
    SettingItem? ExecuteCommand(string name, IReadOnlyList<object?> args, ScriptContext context);

    /// <summary>Calls a built-in zScript function and returns its value.</summary>
    object? CallFunction(string name, IReadOnlyList<object?> args, ScriptContext context);

    /// <summary>
    /// Calls a user-defined zScript function (<c>zs.execfunc(name, ...)</c>): a zScript-language
    /// <see cref="FunctionSetting"/>, or another callable name such as a <c>#VARFUNC</c> variable. The arguments are
    /// %1..%n (and the declared <c>$parameters</c>) inside the function. Lua-language functions never reach the bridge:
    /// the Lua engine runs them itself. Throw if there is no such function.
    /// </summary>
    object? CallUserFunction(string name, IReadOnlyList<object?> args, ScriptContext context);

    /// <summary>Returns the value of a predefined variable (<c>zs.sys.name</c>).</summary>
    object? GetSystemVariable(string name, ScriptContext context);

    /// <summary>Evaluates a zScript expression (<c>azmud.eval("@hp * 2")</c>) and returns its value.</summary>
    object? Evaluate(string expression, ScriptContext context);
}
