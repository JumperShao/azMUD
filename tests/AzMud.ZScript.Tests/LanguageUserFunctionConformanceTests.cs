namespace AzMud.ZScript.Tests;

/// <summary>
/// User functions as cMUD defines them (docs/reference/zscript-language.md §8, pages/docs/scripting/functions.md):
/// #FUNCTION and @name() calls, named and numbered parameters, #RETURN and #RESULT, scope, recursion and its limit.
/// Complements the #FUNCTION examples in <see cref="FlowCommandTests"/>.
/// </summary>
public sealed class LanguageUserFunctionConformanceTests : ScriptTestBase
{
    [Fact]
    public void MySum_from_the_docs()
    {
        // functions.md: #FUNCTION MySum($a,$b) {#RETURN ($a+$b)}; #ECHO @MySum(1,3) shows 4.
        Run("#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}");
        Assert.Equal("4", EchoOf("#ECHO @MySum(1,3)"));
        Assert.Equal("correct", EchoOf("#IF (@MySum(2,3) = 5) {#ECHO correct}"));
        Run("say the total is @MySum(10,20)");
        Assert.Equal("say the total is 30", Host.Sent.Single());
    }

    [Fact]
    public void Variadic_sum_from_the_docs()
    {
        // functions.md: #FUNCTION Sum {$total = 0;#LOOP %numparam {$total = $total + %param(%i)};#RETURN $total}; @Sum(1,2,3,4) = 10.
        Run("#FUNCTION Sum {\n  $total = 0\n  #LOOP %numparam {$total = $total + %param(%i)}\n  #RETURN $total\n}");
        Assert.Equal("10", EchoOf("#ECHO @Sum(1,2,3,4)"));
        AssertNoErrors();
    }

    [Fact]
    public void Check_from_the_docs()
    {
        // functions.md: #FUNCTION Check($a,$b) {#IF (!$a || !$b) {#RETURN 0};#RETURN 1}
        Run("#FUNCTION Check($a,$b) {\n  #IF (!$a || !$b) {#RETURN 0}\n  #RETURN 1\n}");
        Assert.Equal("0", EvalText("@Check(1,0)"));
        Assert.Equal("0", EvalText("@Check(\"\",1)"));
        Assert.Equal("1", EvalText("@Check(a,b)"));
    }

    [Fact]
    public void Result_sets_the_value_and_carries_on()
    {
        // functions.md: #FUNCTION Example {#RESULT "a value";#ECHO "cleaning up"} returns a value, and the #ECHO still runs.
        Run("#FUNCTION Example {#RESULT \"a value\";#ECHO \"cleaning up\"}");
        Assert.Equal("a value", EvalText("@Example()"));
        Assert.Equal("cleaning up", Host.Echoes.Single());
        Run("#FUNCTION Later {#RESULT first;#RESULT second}");
        Assert.Equal("second", EvalText("@Later()"));
    }

    [Fact]
    public void Return_leaves_the_function_from_inside_loops_and_blocks()
    {
        Run("#FUNCTION first() {#LOOP 10 {#IF (%i = 3) {#RETURN %i}};#RETURN 0}");
        Assert.Equal("3", EvalText("@first()"));
        Run("#FUNCTION stop() {#RETURN early;#ECHO never}");
        Assert.Equal("early", EvalText("@stop()"));
        Assert.Empty(Host.Echoes);
    }

    [Fact]
    public void Return_ends_only_the_function_not_the_caller()
    {
        Run("#FUNCTION f() {#RETURN 1}");
        Assert.Equal("1 after", EchoOf("#SAY @f() after"));
        Run("#ALIAS a {#CALL @f();#SAY still here}");
        Input("a");
        Assert.Equal("still here", Host.Echoes.Last());
    }

    [Fact]
    public void A_function_without_return_gives_nothing()
    {
        // functions.md: "Without a #RETURN or #RESULT, the function gives back nothing."
        Run("#FUNCTION quiet() {#ADD n 1}");
        Assert.Equal("[]", EchoOf("#SAY [@quiet()]"));
        Assert.Equal("1", Var("n"));
    }

    [Fact]
    public void Function_names_are_case_insensitive()
    {
        Run("#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}");
        Assert.Equal("5", EvalText("@mysum(2,3)"));
        Assert.Equal("5", EvalText("@MYSUM(2,3)"));
    }

    [Fact]
    public void Arguments_may_be_calls_and_quoted_text_with_commas()
    {
        // functions.md: "A comma inside quotes, braces or a nested call does not split."
        Run("#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}");
        Run("#FUNCTION cat($a,$b) {#RETURN $a+$b}");
        Assert.Equal("5", EvalText("@MySum(%len(abc),2)"));
        Assert.Equal("6", EvalText("@MySum(@MySum(1,2),3)"));
        Assert.Equal("a,bc", EvalText("@cat(\"a,b\",c)"));
        Assert.Equal("x,yz", EvalText("@cat({x,y},z)"));
        Run("#FUNCTION count {#RETURN %numparam}");
        Assert.Equal("2", EvalText("@count(%if(1,a,b),\"c,d\")"));
    }

    [Fact]
    public void Arguments_are_expanded_not_evaluated()
    {
        // cMUD help (#VARFUNC, quoted in zscript-functions.md): "arguments to functions are normally just expanded and not
        // evaluated, so we need the %eval function to force the subtraction of one". azMUD applies this to #FUNCTION
        // calls too. UNVERIFIED for #FUNCTION in cMUD: the help's sentence is about #VARFUNC.
        Run("#FUNCTION same($a) {#RETURN $a}");
        Assert.Equal("1+1", EvalText("@same(1+1)"));
        Assert.Equal("2", EvalText("@same(%eval(1+1))"));
        Assert.Equal("3-1", EchoOf("$n = 3;#SAY @same($n-1)"));
        Run("#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}");
        Assert.Equal("1+12", EvalText("@MySum(1+1,2)")); // "1+1" is text, so + joins
    }

    [Fact]
    public void Missing_and_extra_arguments()
    {
        Run("#FUNCTION f($a,$b) {#RETURN [$a][$b][%3][%numparam]}");
        Assert.Equal("[x][][][1]", EvalText("@f(x)"));
        Assert.Equal("[x][y][z][3]", EvalText("@f(x,y,z)"));
        AssertNoErrors();
    }

    [Fact]
    public void Function_locals_are_its_own()
    {
        // functions.md: "Variables you make with $ in a function are local to it. Globals are shared."
        Run("#FUNCTION setx() {$x = inside;hits = 1;#RETURN $x}");
        Assert.Equal("inside out 1", EchoOf("$x = out;#SAY @setx() $x @hits"));
    }

    [Fact]
    public void Function_side_effects_on_globals()
    {
        // functions.md: #FUNCTION Hurt($amount) {#MATH hp (@hp - $amount);#RETURN @hp}
        Run("#FUNCTION Hurt($amount) {\n  #MATH hp (@hp - $amount)\n  #RETURN @hp\n}");
        SetVar("hp", "100");
        Assert.Equal("90", EvalText("@Hurt(10)"));
        Assert.Equal("90", Var("hp"));
    }

    [Fact]
    public void Function_results_are_values_in_assignments()
    {
        Run("#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}");
        Run("#VAR r @MySum(2,3);s = @MySum(1,1)*10");
        Assert.Equal("5", Var("r"));
        Assert.Equal("20", Var("s"));
    }

    [Fact]
    public void Functions_call_functions_and_recurse()
    {
        // functions.md: "Functions can call functions. A function that calls itself works".
        // Arguments are expanded, not evaluated (see Arguments_are_expanded_not_evaluated), so the recursive call
        // passes %eval($n - 1).
        Run("#FUNCTION fact($n) {#IF ($n <= 1) {#RETURN 1};#RETURN ($n * @fact(%eval($n - 1)))}");
        Assert.Equal("120", EvalText("@fact(5)"));
        Assert.Equal("3628800", EvalText("@fact(10)"));
        Run("#FUNCTION fib($n) {#IF ($n < 2) {#RETURN $n};#RETURN (@fib(%eval($n-1)) + @fib(%eval($n-2)))}");
        Assert.Equal("55", EvalText("@fib(10)"));
        AssertNoErrors();
    }

    [Fact]
    public void Recursion_has_a_depth_limit()
    {
        // functions.md: "stops with a "nesting too deep" error after about 200 levels rather than hanging".
        Run("#FUNCTION down($n) {#RETURN @down($n+1)}");
        Run("#SAY [@down(1)]");
        Assert.Contains(Host.Errors, e => e.Contains("nesting too deep"));
    }

    [Fact]
    public void Moderate_recursion_is_allowed()
    {
        Run("#FUNCTION depth($n) {#IF ($n <= 0) {#RETURN done};#RETURN @depth(%eval($n-1))}");
        Assert.Equal("done", EvalText("@depth(100)"));
        AssertNoErrors();
    }

    [Fact]
    public void Function_in_a_class_from_the_docs()
    {
        // functions.md: "#FUNCTION MySum($a,$b) {#RETURN ($a+$b)} Math" puts the function in the class Math.
        Run("#FUNCTION MySum($a,$b) {#RETURN ($a+$b)} Math");
        Assert.NotNull(Profile.Root.FindClass("Math"));
        Assert.Equal("4", EvalText("@MySum(1,3)"));
    }

    [Fact]
    public void Redefining_a_function_replaces_it()
    {
        Run("#FUNCTION f() {#RETURN 1};#FUNCTION f() {#RETURN 2}");
        Assert.Equal("2", EvalText("@f()"));
    }

    [Fact]
    public void Varfunc_inline_function_from_the_docs()
    {
        // functions.md: #VARFUNC MySum($a,$b) {$a+$b}; #EVALUATE @MySum(2,3) shows 5.
        Run("#VARFUNC MySum($a,$b) {$a+$b}");
        Assert.Equal("5", EchoOf("#EVALUATE @MySum(2,3)"));
    }

    [Fact]
    public void Varfunc_without_parentheses_is_its_text()
    {
        // expressions.md: #VARFUNC double {@hp*2}; @double() is 100 when @hp is 50; "Without the parentheses,
        // @double is the text 50*2."
        SetVar("hp", "50");
        Run("#VARFUNC double {@hp*2}");
        Assert.Equal("100", EchoOf("#EVALUATE @double()"));
        Assert.Equal("50*2", EchoOf("#SAY @double"));
    }
}
