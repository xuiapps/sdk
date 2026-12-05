using System;

namespace Xui.Runtime.IOS;

/// <summary>
/// Requests a native-to-managed wrapper from Mono's AOT compiler. Mono recognizes
/// this attribute by name; it does not require the Microsoft iOS binding assembly.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class MonoPInvokeCallbackAttribute(Type delegateType) : Attribute
{
    public Type DelegateType { get; } = delegateType;
}
