# F# union mirroring

## 1. Purpose

`LondoSpark.Func.FSharp` converts `option` and `Result` across the language
boundary. Mixed solutions quickly need the same for their own discriminated
unions: the F# domain declares

```fsharp
type Preference =
    | Like
    | Curious
    | Neutral
    | Dislike
```

and every C# consumer writes the same two hand-written switches. This document
specifies generating them, and proving the two types still agree.

It is the design for Phase 5 of [`package-spec.md`](package-spec.md), which
already commits to *"explicit case and field mappings"* and *"typed,
reflection-free adapters"*, and which records that *"matching by case name or
field position alone is not a safe general conversion rule"*. This document
turns those commitments into an actionable feature.

## 2. Scope

### In scope

- A C# mirror type declared by hand, validated against an F# union.
- Generated, typed, reflection-free conversion in both directions.
- Compile-time diagnostics for every union shape that cannot be mirrored
  faithfully.

### Boundary-only rule

Mirroring is required **only where a union crosses the C#/F# line**. A union
that is used solely in F# needs no mirror. A union that is used solely in C#
is not an F# union and is out of scope. The C# marker below *is* the
declaration of the boundary, so there is no completeness check and no
requirement to mirror any particular type.

This is the feature's scope control. It keeps the generator a boundary tool
rather than a general-purpose FFI mapper.

### Out of scope

- Generating the C# union. The union is hand-written and stays in the
  consumer's source.
- Generic unions, struct unions, and recursive unions whose cycle passes
  through value-typed case payloads (see section 7).
- Mirrored F# records, modules, functions, classes, and exceptions. Records
  are not choices, and never need a union mirror.
- Any runtime wire format. Conversion is in-process and direct (section 10).
- Runtime reflection of any kind, including `FSharp.Reflection`.

## 3. Why this belongs here

The package exists to make mixed C#/F# solutions express absence, failure, and
domain choices explicitly, and to convert them at boundaries without handwritten
switches. Three of its stated goals land on this feature at once:

- `package-spec.md` §1: *"converting values at language boundaries without
  handwritten case switches"*.
- §5: custom DU adapters require explicit mappings and generated, reflection-free
  adapters.
- §7: *"eventually generate adapters between explicitly mapped C# and F# DUs,
  reducing handwritten conversion switches in mixed-language systems"*.

Without this feature the F# adapter handles only `option` and `Result`, which a
real mixed application exhausts in the first week. With it, the package has a
reason to exist in a mixed solution rather than being a convenience.

The change also inherits the library's existing invariants, which is the real
argument for doing it carefully:

- generated code is compile-time code and adds no runtime dispatch;
- control flow over cases is exhaustive, so an unhandled case is a build error;
- the success path allocates nothing.

A union mirror that used reflection would contradict all three.

**Known risk.** This feature tracks another compiler's output shape. The F#
union representation is stable and is what `FSharp.Reflection` itself reads, but
it is not a public contract. Section 4 pins it with a test so that an F# upgrade
that changes it fails loudly rather than silently generating wrong code.

## 4. The metadata contract

The generator sees F# types as `INamedTypeSymbol` from a referenced assembly.
The following was verified against .NET 11 with an F# library compiled with
`<Nullable>enable</Nullable>` and inspected from a C# consumer.

### 4.1 Detecting a union

F# marks every compiled type with `Microsoft.FSharp.Core.CompilationMappingAttribute`
whose first constructor argument is a `SourceConstructFlags` value:

| Type | Flag value |
| ---- | ---------- |
| Discriminated union | `1` (`SumType`) |
| Record | `2` (`RecordType`) |

Do not hard-code the integer. Resolve the field named `SumType` on the
attribute's parameter enum type and compare against its `ConstantValue`.

Shape heuristics based on `Tag`, `Tags`, or `New` methods are unreliable
without this check, because a hand-written C# type can have the same members.

### 4.2 Reference union shape

For `type Payload = Text of string | Count of int | Both of name: string * count: int`:

| Member | Observed |
| ------ | -------- |
| `Tag` | `int` property |
| `Tags` | nested class of `const int` fields, in declaration order, starting at `0` |
| `IsText` | `bool` property per case |
| `NewText`, `NewCount`, `NewBoth` | static factory per field-bearing case |
| `Text`, `Count`, `Both` | nested case type per **field-bearing** case |
| `Text.Item` | `string` property, for a positional field |
| `Both.name`, `Both.count` | properties named exactly as declared in F# |
| Nullary cases | no nested type; a singleton property, e.g. `Preference` has `Like` and `IsLike` |

Nullary cases have no nested type. Field-bearing cases do. That is already "one
type per case", which is the model C# 15 unions use.

A field-bearing case type **inherits** the union's `Tag` and `Is<Case>`
properties, so its payload must be read from declared members only. Reading
`GetProperties()` without `DeclaredOnly` returns the whole union surface, which
is why the generator reads `GetMembers()`.

A union with a **single case** needs no tag, and F# may omit the `Tags` type
entirely. The generator falls back to the generated `New<Case>` factory, which
still names the case, or for a nullary case to the static property of the union's
own type. A single case with fields has no nested type: F# puts its field
properties on the union itself, so the generator reads them there. Every field
property, nested or not, carries `CompilationMapping(Field, tag, index)`, which
gives the field's order without relying on member order. A union with one case is reported as `LSF0119` anyway,
because it is not a choice.

### 4.3 Nullness

F# emits `NullableContextAttribute` on the type and `NullableAttribute` on any
member that differs from the type default. Roslyn decodes both into
`NullableAnnotation` on fields, properties, and parameters.

Verified: `string` came back `NotAnnotated`, and `string | null` came back
`Annotated`, from a C# consumer. Nullness therefore survives the boundary and is
mechanically checkable. This is what makes section 5 enforceable rather than
aspirational.

### 4.4 Pinning the contract

`tests/LondoSpark.Func.Tests` must assert the rows in 4.2 and 4.3 by reflection
over a fixture union: `CompilationMapping` is `SumType`, `Tags` holds the
expected constants, each field-bearing case has a nested type with the expected
members, and `string | null` is `Annotated`. A change in the F# compiler then
fails this test instead of corrupting generated code.

## 5. Nullability policy

**Nothing in a mirror is nullable.**

- The generated conversion declares no `?` anywhere.
- A payload whose `NullableAnnotation` is `Annotated` is an error (`LSF0114`),
  with the message that absence belongs in `Option<T>`.
- A payload whose `NullableAnnotation` is `None` (oblivious) is also an error.
  Oblivious is how null enters a non-nullable slot: open generic type
  parameters, `obj` payloads, and types from assemblies without annotations.
  Under this policy, oblivious cannot pass as non-null.
- Value types never become `Nullable<T>`. `int option` maps to `Option<int>`.
- Absence is expressed with the library's `Option<TSome>`, never with `T?`.
  This is the same rule as `Some(null)` versus `None`, now enforced at the
  boundary instead of documented.

The F# domain should compile with `<Nullable>enable</Nullable>`, so that `string`
genuinely means non-null and the F# compiler refuses to place `null` in it. The
mirror's non-nullable declaration is then true by construction.

## 6. Design: declared mirror, generated converters

### 6.1 The attribute

Defined in the core package beside `InstructionsAttribute`, so no new dependency
is introduced and the generator matches it by metadata name.

```csharp
namespace LondoSpark.Func;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
public sealed class MirrorFSharpUnionAttribute : Attribute
{
    public MirrorFSharpUnionAttribute(Type union) => Union = union;

    public Type Union { get; }
}
```

### 6.2 The declaration

```csharp
using LondoSpark.Func;
using Shop.Domain;

public readonly record struct Like;
public readonly record struct Curious;
public readonly record struct Neutral;
public readonly record struct Dislike;

// The mirror is the boundary declaration: this union needs to cross into C#.
[MirrorFSharpUnion(typeof(Preference))]
public union Preference(Like, Curious, Neutral, Dislike);
```

**Case type names are the mapping.** A case type's name must equal the F# case
name exactly, because that is how `LSF0111` and `LSF0112` identify a case. A
field-bearing case type declares its fields in declaration order, using the F#
field name for a named field and `Item`-style properties for an unnamed one:

```csharp
public sealed record Text(string Item);             // | Text of string
public sealed record Both(string name, int count);  // | Both of name: string * count: int
```

The C# union is hand-written for four reasons:

- it is visible, documented, and reviewable in the consumer's source;
- it can carry C# members and XML documentation;
- drift becomes a compile error in the direction that matters;
- the generator's scope stays "validate and convert", never "invent a type".

This also matches the existing generators, which attach to a declaration the
consumer wrote.

### 6.3 Generated output

One file per mirror, named after the mirror's full name (containing types
included), in the mirror's namespace, prefixed `<auto-generated/>` and
`#nullable enable`, as `InstructionsGenerator` does. The class is `public` when the
mirror and every type containing it are public, and `internal` otherwise; a nested
mirror's class is prefixed with its containing types' names, as in
`OuterPreferenceMirror`.

```csharp
// <auto-generated/>
#nullable enable
namespace Shop.Contracts;

/// <summary>Converts <see cref="Preference"/> to and from the F# union.</summary>
public static class PreferenceMirror
{
    /// <summary>Converts to the F# union.</summary>
    public static Shop.Domain.Preference ToFSharp(this Preference value) =>
        value switch
        {
            global::Shop.Contracts.Like _ => Shop.Domain.Preference.Like,
            global::Shop.Contracts.Curious _ => Shop.Domain.Preference.Curious,
            global::Shop.Contracts.Neutral _ => Shop.Domain.Preference.Neutral,
            global::Shop.Contracts.Dislike _ => Shop.Domain.Preference.Dislike
        };

    /// <summary>Converts from the F# union; every case is answered.</summary>
    public static Preference FromFSharp(this Shop.Domain.Preference value) =>
        value.Tag switch
        {
            0 => new Like(),      // Like
            1 => new Curious(),   // Curious
            2 => new Neutral(), // Neutral
            3 => new Dislike()  // Dislike
        };
}
```

Rules the generator follows when emitting:

- **Tag literals, not `Tags` references.** The generator reads the constants at
  generation time and emits literals with the case name in a comment. This does
  not depend on `Tags` being public, nor on its name surviving.
- **Casts for field-bearing cases.** F# exposes no property on the union type
  for a case payload, so a payload is read as
  `((Domain.Payload.Text)value).Item` — except in a single-case union, whose
  fields are the union's own properties.
- **Fully qualified case types, read through properties.** `ToFSharp` matches
  `global::Ns.Text @case` and passes `@case.Item`, so a case type may live in any
  namespace and need not be a record: each constructor parameter only needs a
  public property of the same name, compared case-insensitively. A parameter
  without one is `LSF0113`.
- **No `default` arm, no `null` arm.** The switch is over the F# `Tag` and the
  case set is known, so an impossible value throws `InvalidOperationException`,
  matching how the core treats a `default` result.
- **Both extensions in one static class.** The class is named
  `<TypeName>Mirror`, and is emitted only when every diagnostic is clear.

## 7. Supported subset and containment

Version 1 supports reference-type, non-generic unions whose cases hold supported
payloads.

| F# shape | Verdict | Reason |
| -------- | ------- | ------ |
| Reference union, nullary cases | supported | the motivating case |
| Reference union, single- and multi-field cases | supported | nested case types map one-to-one |
| Named case fields | supported | property names are preserved; names are compared case-sensitively |
| Unnamed case fields | supported | positional; only order and type are compared |
| Single-case union | warning `LSF0119` | not a choice; mirror as a record |
| `unit` payload | warning `LSF0120` | collapses to a nullary case |
| Recursive union | error `LSF0115` if the cycle passes only through value-typed case types | C# unions are structs, so a value-typed cycle is infinitely sized; a reference-typed case type breaks the cycle |
| `[<CompilationRepresentation(UseNullAsTrueValue)>]` | error `LSF0116` | the case is represented by `null`, which a union struct cannot express |
| `[<CustomEquality>]`, `[<CustomComparison>]` | error `LSF0117` | the mirror's structural equality would differ from F#'s |
| Generic union | error `LSF0118` | not supported in version 1 |
| `[<Struct>]` union | error `LSF0118` | different metadata shape: one type, `Tag` and mangled fields, no nested case types |
| `private` representation | error `LSF0118` | the case factories are not accessible from C# |

### Payload containment

A mirrored payload must be one of:

- a C# primitive or BCL value type (`int`, `long`, `decimal`, `bool`, `Guid`,
  `DateTimeOffset`, `TimeSpan`, …), or an enum;
- `string`, non-null;
- an F# `option` or `voption` whose element is itself contained. It crosses as
  `LondoSpark.Func.Option<T>` through the F# adapter, so absence never becomes a
  nullable payload.

Anything else is `LSF0113`. The generator does not follow a payload into another
union, a collection, or `Result`: an F# `list` is itself a union, and following
it would drag in FSharp.Core one type at a time. Those are left for a later
version so containment stays predictable.

### Field names

- A payload member named `Item`, `Item1`, `Item2`, … is positional. That is the
  convention F# uses for an unnamed field, and it is the same convention
  `FSharp.Reflection` exposes.
- Unnamed F# fields are therefore compared by order and type only. The C# case
  type must declare the same number of positional parameters in the same order
  and types; parameter names are not compared.
- Named F# fields are compared by name and by position. The comparison ignores
  casing, because the generated conversion is positional: the name is a drift
  check, not part of the encoding. Declaring `Name` in C# against `name` in F#
  is therefore fine, and reads the way C# expects.
- A name that is genuinely different is still `LSF0113`. That is what catches a
  renamed or reordered F# field, which the positional conversion would otherwise
  accept silently.

### Why the case type is never the payload type

It is tempting to collapse a union whose cases have distinct payload types into
`union Preference(int, string)`. Don't.

- **It does not generalise.** `| A of string | B of string` and
  `| A of int | B of int` are legal F# and would have no representation at all,
  because a C# union identifies a case by its type.
- **It loses the case name from the C# API.** `int value => ...` says nothing
  about which case it is, and review cannot see that `B` was dropped.
- **It saves nothing.** A C# union boxes whatever it stores, so a boxed `int`
  costs the same as a boxed `A(int Item)`. Measured in section 10.

So two F# cases with the same payload type become two C# case types:

```csharp
public readonly record struct Alpha(string Item);
public readonly record struct Beta(string Item);

public union Ambiguous(Alpha, Beta);   // | Alpha of string | Beta of string
```

The tag disambiguates, and the case type name *is* the case name. The fixture
`Ambiguous` proves the same string with two different tags never collapses.

## 8. Diagnostics

Numbering continues the generator band after `LSF0100`–`LSF0105`.

| ID | Severity | Fires when | Symbol test |
| -- | -------- | ---------- | ----------- |
| `LSF0106` | Error | the mirror is not a union declaration | not a value type, or no public one-parameter constructors |
| `LSF0107` | Error | the project does not reference FSharp.Core | `CompilationMappingAttribute` does not resolve |
| `LSF0108` | Error | an option payload is mirrored without the F# adapter | `LondoSpark.Func.FSharp.FSharpOptionExtensions` does not resolve |
| `LSF0110` | Error | the mirrored type is not an F# union | no `CompilationMapping` with `SumType`, or the type is not public |
| `LSF0111` | Error | the mirror omits an F# case | an F# case name has no declared case type |
| `LSF0112` | Error | the mirror declares a case the union does not have | a declared case name is absent from the union |
| `LSF0113` | Error | a case payload differs | arity differs, a named field differs, a payload type is not contained, or a parameter has no property of its name |
| `LSF0114` | Error | a payload is `Annotated` or `None` | `NullableAnnotation` on the field, property, or parameter |
| `LSF0115` | Error | a recursive cycle passes only through value-typed case types | walk the payload graph back to the union |
| `LSF0116` | Error | the union uses `UseNullAsTrueValue` | `CompilationRepresentationAttribute` flags |
| `LSF0117` | Error | the union has custom equality or comparison | `CustomEqualityAttribute`, `CustomComparisonAttribute` |
| `LSF0118` | Error | the union is generic, a struct union, or privately represented | `TypeParameters.Length > 0`, `IsValueType`, or `NonPublicRepresentation` in `CompilationMapping` |
| `LSF0119` | Warning | the union has one case | case count is `1` |
| `LSF0120` | Warning | a case holds `unit` | payload is `Microsoft.FSharp.Core.Unit` |

`LSF0111` and `LSF0112` are deliberately opposite: one reports that F# gained a
case, the other that the mirror invented one. Together they make drift
self-correcting in both directions.

Every diagnostic anchors to the C# mirror declaration, so it squiggles on the
line the developer is editing. The F# side needs no source location because
there is nothing to fix there: the mirror is the thing that must change.

## 9. Generator shape

The pipeline follows `InstructionsGenerator`: attribute discovery, describe,
then one source output that reports problems or emits.

```
ForAttributeWithMetadataName("LondoSpark.Func.MirrorFSharpUnionAttribute")
        │
        ▼
   GeneratorAttributeSyntaxContext
        │   TargetSymbol        → the C# union
        │   Attributes[0].ConstructorArguments[0].Value as ITypeSymbol
        │                       → the F# union
        ▼
   Describe → UnionMirror { cases, problems }
        │
        ▼
   RegisterSourceOutput: report problems, or AddSource
```

The described model mirrors the existing `InstructionSet`/`Problem` records and
uses `EquatableArray` so that incremental caching compares by value:

```csharp
internal sealed record UnionMirror(
    string? Namespace,
    string TypeName,
    string HintName,
    string FSharpType,
    EquatableArray<MirrorCase> Cases,
    EquatableArray<Problem> Problems);

internal sealed record MirrorCase(
    string Name,
    int Tag,
    EquatableArray<MirrorField> Fields);

internal sealed record MirrorField(string Name, string Type, bool IsNamed);
```

Constraints on the implementation:

- the generator project stays `netstandard2.0` and references only
  `Microsoft.CodeAnalysis.CSharp`;
- **no `FSharp.Core` reference**; the F# shape is read from symbols, and the
  attribute's enum is resolved by field name rather than by loading the enum;
- no assembly scanning and no `Compilation.GetTypeByMetadataName` lookup: the
  `typeof` argument already carries the symbol, which keeps the node
  per-declaration and the IDE fast.

## 10. Performance contract

Conversion is in-process and direct. There is no serialisation between C# and
F#, so no wire format is involved in this feature; the network boundary is a
separate concern and is not affected by the mirror.

The generated path must satisfy the same invariants as `Option` and `Result`,
measured with `BenchmarkDotNet` on .NET 11 (Short job; timings are directional,
allocations are exact):

| Operation | Mean | Allocated | Why |
| --------- | ---- | --------- | --- |
| `ToFSharp`, nullary case | 1.8 ns | 0 B | reads the tag, returns the F# singleton |
| `FromFSharp`, nullary case | 3.5 ns | 24 B | the C# union boxes its case on construction |
| `ToFSharp`, field-bearing case | 4.6 ns | 32 B | the F# case is itself a heap object |
| `FromFSharp`, field-bearing case | 4.5 ns | 32 B | the C# union boxes its case |

Two numbers are worth reading carefully.

**The generated switch allocates nothing of its own.** Every allocation above
belongs to one of the two representations: a C# 15 union boxes the case it is
given, and an F# reference union's case is a heap object. The conversion adds
nothing on top; the allocation tests assert that `FromFSharp` costs exactly what
constructing the union by hand costs.

**Collapsing case types to payload types would not save those allocations.** A
`union Preference(int, string)` still boxes the `int`, because the union stores
its case behind a reference. The wrapper types are free at runtime; they exist
to carry the case name, and removing them would make `A of string | B of string`
unrepresentable. So the shortcut is rejected on correctness grounds and buys no
performance.

Two implementation notes:

- **Do not reach for `FSharpValue.GetUnionFields`.** It allocates an `object[]`
  per call and is one to two orders of magnitude slower. Avoiding it is the
  point of generating the switches.
- **The union struct holds the largest case inline**, so a mirror with one huge
  case costs that size on every conversion. This is the same warning the
  `README` gives for `Result`; keep large payloads reference-typed.

The dominant performance risk of this feature is **build time, not runtime**.
The per-declaration pipeline in section 9 exists to keep IDE latency flat; an
assembly-scanning design would re-walk the reference graph on every keystroke.

`benchmarks/` gains `UnionMirrorBenchmarks` with `[MemoryDiagnoser]`, and the
allocation tests assert that the conversion adds nothing to the cost of
constructing the union itself.

## 11. Test plan

1. **Round-trip properties** (`FsCheck` under `TUnit`): for each fixture union,
   `FromFSharp(ToFSharp(x))` is equivalent to `x`, and `ToFSharp(FromFSharp(y))`
   is equivalent to `y`. Use a case-aware comparer, not `=`. F# structural
   equality and C# record equality disagree on `NaN`, so `=` produces a flaky
   failure that looks like a generator bug.
2. **Every case is covered** by a deterministic test as well as the property, so
   a property that never generates a case cannot hide a broken switch.
3. **Diagnostic tests**, one per rule in section 8, compiling a fixture with the
   generator attached, in the style of `ImportUnionCasesTests`.
4. **Nullness tests**: a `string | null` fixture field reports `LSF0114`; an
   oblivious field, such as an open generic payload, reports `LSF0114` too.
5. **Metadata contract tests**: the rows in 4.2 and 4.3, asserted by reflection
   in `tests/LondoSpark.Func.Tests`, so an F# upgrade that changes the
   representation fails here.
6. **Allocation test**: the benchmark assertion from section 10, mirrored as a
   unit test in `AllocationTests` where practical.

## 12. Delivery slice

The first slice proves the design end to end and nothing more.

1. `MirrorFSharpUnionAttribute` in the core package.
2. Union detection by `CompilationMapping(SumType)`, and the payload and
   nullability reads, as a pure function over `INamedTypeSymbol`.
3. Generation for nullary cases only, plus `LSF0111`/`LSF0112` drift checks.
4. One fixture union and one hand-written mirror in the tests.
5. The round-trip property and one diagnostic test.

**Done when:** the fixture round-trips through `FsCheck` in both directions, and
deleting a case from either side fails the build with a message that names the
missing case.

Later slices, in order: field-bearing cases and payload containment; the
nullability rule; the recursive, `UseNullAsTrueValue`, custom-equality, generic,
and struct diagnostics; the metadata contract test; the benchmark.

## 13. Deferred

- **`partial union` members.** The generated conversions stay in a
  `PreferenceMirror` static class. Extension methods already read as instance
  calls, and the union stays a plain data type with no boundary code on it.
- **Transitive payload containment.** Another mirrored union, `Result`,
  collections, and `ImmutableArray` are not accepted as payloads yet.
- **Struct and generic F# unions.** Both have representations that need a
  second adapter; they are rejected with `LSF0118`.
- **Single-case unions as record mirrors.** `LSF0119` is advisory; the mirror is
  still a union with one case.

`Option<T>` payloads are settled: an F# `option` or `voption` crosses as
`LondoSpark.Func.Option<T>` through the F# adapter, so absence is never a
nullable payload.

## 14. Decision log

- **C# marker, not F# marker.** A Roslyn generator cannot see F# source, so an
  F# attribute requires scanning `ReferencedAssemblySymbols` on every
  compilation and produces diagnostics with no source location (`Location.None`).
  The C# marker is per-declaration, incremental, and squiggles on the line the
  developer edits.
- **No completeness check.** Because mirroring is required only at the boundary,
  the marker is the complete statement of intent. An F#-side attribute would
  only be needed to prove that every DU is mirrored, which is not a requirement.
- **Hand-written union, generated converters.** Generating the union would hide
  it from review and documentation, and would let the generator invent a public
  type. Validation plus conversion keeps the generator's job small.
- **Never nullable.** F# nullness reaches metadata, so the rule is enforceable
  with a diagnostic rather than a convention. Absence is `Option<T>`.
- **No wire format.** C# and F# are in-process, so the union is never serialised
  between them and no encoding decision belongs in this feature.
- **One case type per F# case, never the bare payload type.** A union whose case
  types were payload types could not express `A of string | B of string`, and it
  would lose the case name from the C# API. It also buys nothing: a C# union
  boxes its case either way, so the allocation is identical.
- **A single-case union may omit `Tags`.** F# needs no tag when there is one
  case, so the generator falls back to the generated `New` factory to name it.
  This is why the metadata contract is pinned by a test rather than assumed.
- **FSharp.Core is required in the mirroring project.** Without it,
  `CompilationMappingAttribute` does not resolve and the union is
  indistinguishable from an ordinary type. `LSF0107` says so instead of
  reporting the misleading `LSF0110`.
- **The conversions stay in a static `…Mirror` class.** Extension methods
  already read as instance calls, and the union remains a plain data type.
- **An F# `option` payload crosses as `Option<T>`.** It is the one reference
  payload whose nullability is already handled: `None` is a null reference in
  F#, and the adapter converts it, so `LSF0114` does not fire and the C# side
  never sees a nullable payload.
- **Case types are `readonly record struct` by default.** A struct holding a
  reference is the same size as the reference and allocates nothing, so a
  `string` payload does not justify a class.
- **Field names compare case-insensitively.** The conversion is positional, so a
  name is a drift check rather than part of the encoding. `Name` in C# and
  `name` in F# describe one field; a different name is still `LSF0113`, which is
  what catches a rename or a reorder.

## 15. Using it in your own solution

Three things are easy to get wrong.

**Reference the package, not the project.** Analyzers and generators do not flow
through `ProjectReference`, so a solution that references `LondoSpark.Func` as a
project gets the types and none of the checks: the attribute does nothing and
`ToFSharp` does not exist. Consume the package, where the generator ships under
`analyzers/dotnet/cs`, or add the analyzer projects explicitly:

```xml
<ProjectReference Include="…/LondoSpark.Func.Generators.csproj"
                  OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
<ProjectReference Include="…/LondoSpark.Func.Analyzers.csproj"
                  OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
```

**Keep the imports apart.** The mirror carries the union's name, so a file that
imports both namespaces sees two `Preference`s. Only boundary files need both,
and there an alias settles it:

```csharp
using Domain = Shop.Domain;   // the F#
using Shop.Contracts;         // the mirror, and its ToFSharp/FromFSharp
```

UI and contract files import `Shop.Contracts` alone; the extension methods live
there, so nothing else is needed.

**One namespace per mirror.** Case types are matched by name, so two unions that
both have a `Like` case cannot share a namespace.

To read the generated file while debugging:

```sh
dotnet build -p:EmitCompilerGeneratedFiles=true -p:CompilerGeneratedFilesOutputPath=obj/gen
```
