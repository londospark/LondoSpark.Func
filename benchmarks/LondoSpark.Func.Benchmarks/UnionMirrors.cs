using LondoSpark.Func;

namespace LondoSpark.Func.Benchmarks.Mirroring;

public readonly record struct Like;

public readonly record struct Curious;

public readonly record struct Neutral;

public readonly record struct Dislike;

public readonly record struct Unknown;

[MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Preference))]
public union Preference(Like, Curious, Neutral, Dislike, Unknown);

public readonly record struct Nothing;

public readonly record struct Text(string Item);

public readonly record struct Count(int Item);

public readonly record struct Both(string name, int count);

[MirrorFSharpUnion(typeof(global::LondoSpark.Func.Fixtures.Payload))]
public union Payload(Nothing, Text, Count, Both);
