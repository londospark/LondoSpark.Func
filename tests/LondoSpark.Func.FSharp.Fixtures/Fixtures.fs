namespace LondoSpark.Func.Fixtures

/// <summary>Nullary cases only: the motivating shape for a mirror.</summary>
type Preference =
    | Like
    | Curious
    | Neutral
    | Dislike
    | Unknown

/// <summary>Nullary, positional, and named fields in one union.</summary>
type Payload =
    | Nothing
    | Text of string
    | Count of int
    | Both of name: string * count: int

/// <summary>A nullable payload, which no mirror may declare.</summary>
type Contact =
    | Email of address: (string | null)
    | Phone of number: string

/// <summary>A struct union, whose metadata shape differs from a reference union.</summary>
[<Struct>]
type Token =
    | Valid of expiry: int
    | Expired

/// <summary>Not a union at all.</summary>
type NotAUnion =
    { Name: string }

/// <summary>A recursive union; legal to mirror only when the case type is a reference type.</summary>
type Expression =
    | Literal of int
    | Add of Expression * Expression

/// <summary>One case is not a choice.</summary>
type OnlyOne =
    | Single of int

/// <summary>A unit payload carries no information.</summary>
type HasUnit =
    | Done of unit
    | Again

/// <summary>A generic union is out of scope for this version.</summary>
type Wrapper<'a> =
    | Wrap of 'a
    | Empty

/// <summary>Represents its nullary case as a null reference.</summary>
[<CompilationRepresentation(CompilationRepresentationFlags.UseNullAsTrueValue)>]
type NullTrue =
    | Absent
    | Present of int

/// <summary>Custom equality cannot be reproduced by a structural mirror.</summary>
[<CustomEquality; NoComparison>]
type Custom =
    | One of int
    | Two of string

    override this.Equals(other) =
        match other with
        | :? Custom as other ->
            match this, other with
            | One left, One right -> left = right
            | Two left, Two right -> left = right
            | _ -> false
        | _ -> false

    override this.GetHashCode() =
        match this with
        | One value -> value
        | Two text -> text.Length

/// <summary>Payloads a mirror cannot contain.</summary>
type Unsupported =
    | Payload of obj
    | Numbers of int list

/// <summary>Two cases with the same payload type: only the tag tells them apart.</summary>
type Ambiguous =
    | Alpha of string
    | Beta of string

/// <summary>Option payloads cross as the library's Option type.</summary>
type Aliases =
    | Nickname of name: string option
    | Handle of handle: string voption
    | Absent

/// <summary>A union whose cases are private to its module: C# cannot construct them.</summary>
type Hidden =
    private
    | Shown
    | Concealed

    static member Make(shown: bool) = if shown then Shown else Concealed

/// <summary>UseNullAsTrueValue combined with another representation flag.</summary>
[<CompilationRepresentation(CompilationRepresentationFlags.UseNullAsTrueValue ||| CompilationRepresentationFlags.Instance)>]
type NullTrueCombined =
    | Nowhere
    | Somewhere of int

/// <summary>One nullary case: F# omits Tags and the New factory.</summary>
type Lonely =
    | Alone
