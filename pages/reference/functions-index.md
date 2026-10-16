A function starts with `%` and returns a value you can use anywhere a value goes: `#SHOW %upper(hello)`,
`#IF (%len(@target) > 0) {...}`. Your own functions, made with [[#FUNCTION]], are called with `@name(...)`. See
[Functions](../../scripting/functions.md) for calling them and writing your own.
