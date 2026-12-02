using System;

namespace LondoSpark.Func;

/// <summary>Declares that the annotated C# union mirrors an F# union at the language boundary.</summary>
/// <remarks>
/// <para>
/// The annotated type must be a union with one case type per F# case, named after the F# case. The generator
/// validates the two declarations against each other and, when they agree, writes typed conversions in both
/// directions: <c>ToFSharp</c> and <c>FromFSharp</c>. When they do not agree, the build fails.
/// </para>
/// <para>
/// Only unions that actually cross the C#/F# boundary need a mirror. A union used on one side alone needs nothing.
/// </para>
/// <para>
/// The conversion is reflection-free: it switches on the F# <c>Tag</c> and constructs cases through their
/// generated factory methods, so a union whose cases carry no fields converts without allocating.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// [MirrorFSharpUnion(typeof(Shop.Domain.Preference))]
/// public union Preference(Like, Curious, Neutral, Dislike);
///
/// Preference liked = new Like();
/// Shop.Domain.Preference domain = liked.ToFSharp();
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class MirrorFSharpUnionAttribute : Attribute
{
    /// <summary>Initialises the attribute with the F# union it mirrors.</summary>
    /// <param name="union">The F# discriminated union type that crosses the boundary.</param>
    public MirrorFSharpUnionAttribute(Type union) => Union = union;

    /// <summary>Gets the F# discriminated union type that crosses the boundary.</summary>
    public Type Union { get; }
}
