namespace AzMud.Lua;

/// <summary>
/// Marks a static method as a reverse P/Invoke target for Mono's ahead-of-time compiler (iOS). Mono matches the
/// attribute by name, so this local definition works without a reference to Xamarin/.NET for iOS assemblies.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class MonoPInvokeCallbackAttribute(Type delegateType) : Attribute
{
    public Type DelegateType { get; } = delegateType;
}
