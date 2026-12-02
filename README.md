# LondoSpark.Func

Small, dependency-light functional primitives for explicit absence and expected
failure in C# 15.

The project is early in development; its API and package layout may change.

## Projects

- `src/LondoSpark.Func` — core `Option<T>` and `Result<TSuccess, TFailure>` types,
  LINQ query operators, and conversions between `Option<T>` and `Result<T, Unit>`.
- `src/LondoSpark.Func.Analyzers` — Roslyn analyzers, bundled into the core package.
- `src/LondoSpark.Func.Generators` — the source generators for instruction sets
  (`Program<TOp, T>`), `[AsyncResult]` types, `[MonadTransformer]` types, and F#
  union mirrors, bundled into the core package.
- `src/LondoSpark.Func.Json` — `System.Text.Json` converters for `Option<T>` and
  `Result<TSuccess, TFailure>`.
- `src/LondoSpark.Func.AspNetCore` — maps options, results, and validations to HTTP
  results and field-keyed validation problems.
- `src/LondoSpark.Func.FSharp` — typed conversions to and from F# `option`,
  `voption`, and `Result`, including values whose payload types are nullable.
- `tests/LondoSpark.Func.Tests` — TUnit tests and FsCheck monad-law properties.
- `tests/LondoSpark.Func.FSharp.Compatibility` — an F# consumer smoke test for
  the C# interop package.
- `docs/package-spec.md` — design and delivery plan.
- `docs/union-mirroring.md` — design for mirroring F# unions into C# unions at the
  language boundary.

The F# adapter is optional; consumers of the core package do not acquire
FSharp.Core unless they reference `LondoSpark.Func.FSharp`.

## Build and test

Requires the .NET 11 SDK.

```sh
dotnet build LondoSpark.Func.slnx
dotnet test --project tests/LondoSpark.Func.Tests/LondoSpark.Func.Tests.csproj
dotnet run --project tests/LondoSpark.Func.FSharp.Compatibility/LondoSpark.Func.FSharp.Compatibility.fsproj
```

The core library has no runtime dependencies; the F# adapter depends on
FSharp.Core. The test project uses TUnit and TUnit.FsCheck on Microsoft Testing
Platform. The F# compatibility project verifies that both adapters preserve
option/result cases and payloads.

Nullable reference annotations guide C# callers. `Option<T>` and
`Result<TSuccess, TFailure>` preserve nullable payloads in their explicit cases:
`Some(null)` remains distinct from `None`, and a null success remains distinct
from a null failure. In C#, use nullable type arguments such as `string?` when
a payload may be nullable. With nullable checking enabled, F# has corresponding
nullness types, such as `string | null`, and warns when a nullable value is used
where a non-null value is expected.

`Option<T>`, `Result<TSuccess, TFailure>`, and `Validation<TSuccess, TValidationError>` store
their active case inline and implement the C# union pattern, so switch expressions
over their cases are exhaustive and do not box. Reading the object-typed `Value`
protocol property directly boxes a present case (`None` uses one shared instance);
ordinary case switches use the typed accessors instead. Composition (`Select`, `Bind`, `Apply`, equality, hashing) on the
success path allocates nothing, and the test suite asserts that. `Result` stores both
payloads inline, so it is as large as both plus a tag; keep failure payloads small or
reference-typed on hot paths.

### Matching cases

Each union's cases are nested types: `Option<T>.Some`, `Result<TSuccess,
TFailure>.Success` and `.Failure`, `Validation<TSuccess, TValidationError>.Success` and
`.Failure`, and `Program<TOp, T>.Done` and `.Pending`. `None` is shared by every option. C# cannot infer type arguments in a
pattern, so import the closed union type once per file and the cases need none:

```csharp
using static LondoSpark.Func.Result<Shop.Customer, Shop.CustomerError>;

var message = registration switch
{
    Success(var customer) => $"Registered {customer.Id}",
    Failure(var error) => error.Describe()
};
```

The switch stays exhaustive with no `default` arm and no `null` arm. Build values
with the [prelude](#prelude) (`success(customer)`, `failure(error)`, `some(x)`,
`none`); the cases also convert implicitly, so `new Success(...)` works where you
prefer it. Type arguments in a
`using static` directive are namespace-qualified, because one using directive
cannot see another's imports.

When a file matches several unions with the same case names, such as
`Option<string>` and `Option<Customer>`, import one and alias the other:

```csharp
using static LondoSpark.Func.Option<string>;
using FoundCustomer = LondoSpark.Func.Option<Shop.Customer>;

FoundCustomer.Some(var customer) => ...
```

Generic code, where the type arguments are type parameters, names the union:
`Result<T, string>.Success(var value)`.

You rarely type the import yourself. When a case is not in scope — you write
`Success(var c)` in a switch over a `Result<Customer, CustomerError>`, or
`return taken ? new Failure(e) : new Success(c);` from a method returning one — the IDE offers
**Add `using static LondoSpark.Func.Result<Shop.Customer, Shop.CustomerError>;`**.
If that import would clash with one already in the file, or the union is over type
parameters, it offers to qualify the name in place instead. Cases already written
in full, `Result<Customer, CustomerError>.Success(...)`, are reported as `LSF0002`
suggestions whose fix adds the import and shortens every one of that union's cases
in the file.

### Prelude

Build values with the prelude rather than constructors; it reads like
LanguageExt:

```csharp
using static LondoSpark.Func.Prelude;

Option<Customer> Find(int id) =>
    customers.TryGetValue(id, out var customer) ? some(customer) : none;

Result<Customer, CustomerError> Register(NewCustomer candidate) =>
    IsTaken(candidate.Email)
        ? failure<CustomerError>(new AlreadyRegistered(candidate.Email))
        : success(Add(candidate));
```

`success` and `failure` know only one side of the result, so they return a small
struct that converts implicitly to whichever `Result` or `Validation` the context
expects; a `failure(error)` becomes a validation with that one error. Nothing is
allocated. `none` is the shared `None`, which converts to an absent option of any
type, and every option's boxed `Value` for `None` is the same object. Set
`<LondoSparkFuncPrelude>true</LondoSparkFuncPrelude>` in a project file to import
the prelude in every file, and typing `some`, `none`, `success`, or `failure`
without it offers **Add `using static LondoSpark.Func.Prelude;`**. The prelude
builds values; matching still names the cases, `Success(var c)`.

C# does not infer a generic method's type arguments through implicit conversions,
so a lambda handed to `Bind` cannot work out its result type from `success` and
`failure` alone. Name the lambda's return type, or pass a method:

```csharp
source.Bind(Result<int, string> (value) => value > 0 ? success(value) : failure("negative"));
source.Bind(Validate);   // static Result<int, string> Validate(int value) => ...
```

The same holds for `SelectMany` and query syntax, which compiles to it. A `from`
clause over a method that returns a `Result` works; one written directly as
`success(...)` or `failure(...)` does not, and a plain computed value is a `let`:

```csharp
var total = from value in source
            from half in Halve(value)       // Halve returns Result<int, string>
            let doubled = value * 2
            select half + doubled;
```

`some` returns a real `Option<T>`, so option lambdas need neither.

For the same reason, `success` and `failure` infer the payload's own type. When it is
a case of a union, or a subclass, of the result's declared type — `AlreadyRegistered`
for a `CustomerError` — name the wider type, as in `failure<CustomerError>(...)` above.
The compiler reports the narrower one as CS0029, and the IDE fix supplies the type
argument.

Two things to watch:

- A member of your own type named `Success`, `Failure`, or `Some` hides the imported
  case in expression positions such as `Failure => ...`. Rename the member, or write
  `Failure(_)`.
- In a conditional, `cond ? default : new Some(value)` makes `default` a
  `default(Some)`, which is a present `Some(null)`, not `None`. Write `new None()`.

A struct always has a zero value, so every union defines what `default` means.
`default(Option<T>)` is `None`, and every option contains a case. `Result` has
no natural zero value, so `default(Result<TSuccess, TFailure>)` contains no
case: `HasValue` is `false`, the case patterns do not match, and `Value` throws
`InvalidOperationException` rather than reporting a fabricated success or
failure. Every extension method throws the same exception for such a value.
`Validation` and `ErrorResult` follow the same rule.

These annotations are compile-time guidance, not runtime validation. The core
does not null-check payloads: explicitly nullable values can be carried
through `Option` and `Result`, but dereferencing or invoking a null payload
without handling it can fail at runtime. Delegates are checked only where they are
stored to run later — the steps of a `Program`, a transformer, or a generated
result type — so a null one fails where it was passed rather than deep inside an
interpreter; elsewhere a null delegate fails when it is invoked. Suppressing warnings or passing
unannotated values across interop boundaries does not make them non-null.
`ToOption()` is the boundary helper that treats nullable input as absence;
directly constructing a `Some` or a `Success`/`Failure` preserves that case and
payload.

`Option<TSome>` and `Result<TSuccess, TFailure>` compare structurally: values are
equal when they hold the same case with equal payloads. They implement
`IEquatable<T>` and expose `==` and `!=`. `ToString()` renders the active case
(`Some(42)`, `Some(null)`, `None`, `Success(42)`, `Success(null)`, `Failure(error)`), so
log output is readable. `Validation` compares the same way; a failure's
`NonEmptyList<T>` compares item by item.

`LondoSpark.Func.Json` supplies the converters when these values cross a JSON
boundary: an option is `null` for `None` or `{"some": value}` for `Some`, and a
result is `{"success": value}` or `{"failure": error}`. The object wrapper keeps
`Some(null)` distinct from `None`. The wrapper's property names follow the
configured `PropertyNamingPolicy` and `PropertyNameCaseInsensitive`, and the
payload's type metadata is resolved once per configuration.

```csharp
var options = new JsonSerializerOptions { WriteIndented = true };
options.AddLondoSparkFuncConverters();
```

`AddLondoSparkFuncConverters` closes converters over runtime types, so it is marked
`RequiresDynamicCode`. Native AOT and trimmed applications register each closed type
instead:

```csharp
options.AddOptionConverter<Customer>().AddResultConverter<Customer, string>();
```

`LondoSpark.Func.AspNetCore` maps the same values to endpoints. `ValidationError`
carries a field name and a message, so a validation problem is grouped the way a
form expects:

```csharp
app.MapGet("/customers/{id:int}", (int id) => directory.Find(id).ToHttpResult());

app.MapPost("/customers", (CustomerRequest request) =>
    CustomerValidation.Validate(request)
        .Bind(directory.Register)
        .ToHttpResult(
            customer => TypedResults.Created($"/customers/{customer.Id}", customer),
            IResult (error) => error switch
            {
                InvalidRequest invalid => invalid.Errors.ToValidationProblem(),
                AlreadyRegistered taken => TypedResults.Problem(
                    $"A customer with email '{taken.Email}' already exists.",
                    statusCode: StatusCodes.Status409Conflict)
            }));
```

`Validation` gathers problems applicatively; `ToResult()` collapses that list into
one failure value so the remaining steps sequence with `Bind`. The mapping switch
names the domain's own error cases, so the boundary reads without generic case
types to spell out.

`ToHttpResult` is also the shorthand when a value maps in one call: an option is
`200` or `404`, a result is `200` or the result your failure handler returns, and a
validation is `200` or a field-keyed `400`. Any validation error type works by
projecting it onto `ValidationError`; `Validation<TSuccess, ValidationError>` needs
no projection, and `NonEmptyList<ValidationError>.ToValidationProblem()` builds the
`400` payload for a case handled on its own. Every overload returns a typed
`Results<TSuccess, TFailure>`, so OpenAPI sees both responses. When a callback's
branches return different result types, as in the failure switch above, give the
lambda an explicit `IResult` return type.
`NonEmptyList<T>.ToSeparatedString` joins messages, and `Result.ToExitCode()` maps a
CLI result to a process exit code.

The local BenchmarkDotNet project is deliberately outside the solution; CI
builds it so it cannot rot, but does not run it. It uses BenchmarkDotNet 0.16.0-preview.2 for .NET 11 support.
Run a short comparison of the boxed and inline Option and Result
representations with:

```sh
dotnet run --project benchmarks/LondoSpark.Func.Benchmarks/LondoSpark.Func.Benchmarks.csproj --configuration Release -- --filter '*RepresentationBenchmarks*' --job Short
```

Short-run timings are directional; the memory diagnoser is useful for checking
whether case matching allocates. Use **Ctrl+F5** in VS Code to run without
attaching the debugger, which can distort timing.

## Examples

[`examples/`](examples) contains small projects that use the library the way an
application would: a domain library, a console pipeline, an ASP.NET Core minimal
API, `System.Text.Json` converters, an F# consumer, an asynchronous checkout written
as one query and again with `await`, a scripted game built on `Program<TOp, T>`,
and a release runbook built on a program composed with a result. They build with
the solution, and their README records the helpers the examples had to write
themselves.

## Analyzers

The core package ships Roslyn analyzers and code fixes for C# consumers, so no
extra reference is needed. `Result<TSuccess, TFailure>`, `Validation<TSuccess, TValidationError>`,
`ErrorResult<TSuccess, TFailure>`, `Program<TOp, T>`, `[AsyncResult]` types, and `[MonadTransformer]` types over them are structs, so `default`, `new()`, and arrays
created without an initializer can produce a value with no case; `Option<TSome>`
needs no rule because its zero value is `None`.

| Rule | Default | Detects |
| ---- | ------- | ------- |
| `LSF0001` | Error | `default(T)`, `default` literals, `new T()`, and `new T[n]` for those types |
| `LSF0002` | Info | a case spelled through its closed union, such as `Result<A, B>.Success`, that a `using static` import would shorten; the fix adds the import and shortens the file |
| `LSF0003` | Error | `await` of an option, result, `none`, or `failure(...)` in a method that cannot return its absent or failed case |
| `LSF0004` | Warning | an unfiltered `catch` that would swallow the short-circuit of an awaited option or result |
| `LSF0005` | Error | `async Option<T>` or an `[AsyncResult]` method awaiting something that can suspend |
| `LSF0006` | Warning | a call to, or method group of, `FSharpType.GetUnionCases`, `FSharpValue.GetUnionFields`, or `FSharpValue.MakeUnion` |
| `LSF0100` | Error | `[Instructions<TOp>]` on a class that is not a top-level, non-generic static partial class |
| `LSF0101` | Error | `[Instructions<TOp>]` whose `TOp` is not a union |
| `LSF0102` | Error | an instruction case that does not implement `IInstruction<TResult>` exactly once |
| `LSF0103` | Error | `[AsyncResult<TFailure>]` on a type that is not a top-level partial struct (not a record struct) with one unconstrained type parameter |
| `LSF0104` | Error | `[MonadTransformer]` on a type that is not a top-level partial record struct wrapping `Outer<Option<T>>` or `Outer<Result<T, E>>` |
| `LSF0105` | Error | `[MonadTransformer]` over an outer monad the generator cannot wrap a value in, without a `Pure` declared |
| `LSF0106` | Error | `[MirrorFSharpUnion]` on a type that is not a union declaration |
| `LSF0107` | Error | a mirroring project that does not reference FSharp.Core |
| `LSF0108` | Error | an option payload mirrored without `LondoSpark.Func.FSharp` |
| `LSF0110` | Error | `[MirrorFSharpUnion(typeof(T))]` where `T` is not an F# union |
| `LSF0111` | Error | a mirror that omits an F# case |
| `LSF0112` | Error | a mirror that declares a case the F# union does not have |
| `LSF0113` | Error | a case payload that differs, that the mirror cannot contain, or that has no property to read it back |
| `LSF0114` | Error | a payload that F# may leave null, or that is oblivious |
| `LSF0115` | Error | a recursive union whose mirror case is a value type |
| `LSF0116` | Error | a union that represents a case as null |
| `LSF0117` | Error | a union with custom equality or comparison |
| `LSF0118` | Error | a generic, struct, or privately represented F# union |
| `LSF0119` | Warning | a single-case union, which is not a choice |
| `LSF0120` | Warning | a `unit` payload, which carries no information |

A suppressor clears CA2012 on query expressions that produce a `ValueTask` of an
`Option` or `Result`: `await (from ... select ...)` consumes the task once, but the
compiler hides the final `SelectMany` from CA2012. Other `ValueTask` misuse is still
reported.

The code fixes also respond to the compiler: a case name that is not in scope
(CS0246, CS0103) or that resolves to another imported union's case (CS8121) offers
the import, or the qualified name when an import would clash. See
[Matching cases](#matching-cases).

Arrays with an initializer (`new[] { first, second }`) and zero-length arrays are
not reported, because they hold no zero values. The library never creates such a
value, so the rule only fires on hand-written zero values. Zeroing the analyzer
cannot see — unassigned fields, array elements zeroed elsewhere, and generic
`default` — is still rejected at runtime: `HasValue` is `false`, and `Value` and
every operation throw `InvalidOperationException`. If an error is too strict while migrating, lower it:

```ini
# .editorconfig
[*.cs]
dotnet_diagnostic.LSF0001.severity = warning
```

## Implicit usings

The package adds a project-wide `global using LondoSpark.Func;` by default, so
`Option<T>` and `Result<TSuccess, TFailure>` are available without a per-file
`using`. It is a `Using` item shipped in the package's `buildTransitive` assets —
the same mechanism TUnit uses for `TUnit.Core`.

Because `Option`, `Result`, `Some`, `None`, `Success`, and `Failure` are common
names, opt out when they collide with another library:

```xml
<PropertyGroup>
  <LondoSparkFuncImplicitUsings>false</LondoSparkFuncImplicitUsings>
</PropertyGroup>
```

Without the global using, add `using LondoSpark.Func;` per file, or add it
yourself to a `GlobalUsings.cs`.

Both packages deliver the analyzer and the global using. `LondoSpark.Func.FSharp`
depends on the whole of `LondoSpark.Func`, so referencing the F# package alone is
enough for C# code in the same project. `LondoSpark.Func.Json` and
`LondoSpark.Func.FSharp` add `global using LondoSpark.Func.Json;` and
`global using LondoSpark.Func.FSharp;` under the same switch.

## Pre-release risks

This is a pre-release. The following behaviours are deliberate and can break a
consumer on upgrade:

- **`LSF0001` is an error by default.** Code that zero-initialises a
  `Result<TSuccess, TFailure>`, `Validation<TSuccess, TValidationError>`, or
  `ErrorResult<TSuccess, TFailure>` stops compiling. Lower it with
  `dotnet_diagnostic.LSF0001.severity = warning` in `.editorconfig`.
- **The global using is on by default.** Projects that also import another library
  defining `Option`, `Result`, `Some`, `None`, `Success`, `Failure`, or `Validation`
  can hit CS0104 ambiguity; set
  `<LondoSparkFuncImplicitUsings>false</LondoSparkFuncImplicitUsings>`.
- **The zero-value contract changed.** `default(Option<T>)` is now `None`;
  `default(Result<TSuccess, TFailure>)` contains no case, so `Value` and every
  operation throw `InvalidOperationException`.
- **`net11.0` and C# 15 only.** Consumers must target .NET 11 with a compiler that
  supports union types.
- **No compatibility baseline.** Nothing has been published to NuGet.org, so package
  validation and public-API baselines are not enforced yet; a pre-1.0 minor version
  may contain breaking changes.

## Using the library

The samples below build values with the prelude, so they assume
`using static LondoSpark.Func.Prelude;` (or `<LondoSparkFuncPrelude>true</LondoSparkFuncPrelude>`).

### Fluent composition

Use `Option<T>` when a missing value is an expected outcome. Convert nullable
data at the boundary, then use `Bind` to compose steps that can also produce no
value. `None` skips the remaining steps:

```csharp
static Option<int> ParseInteger(string text) =>
    int.TryParse(text, out int value) ? some(value) : none;

static Option<int> Divide(int numerator, int denominator) =>
    denominator == 0 ? none : some(numerator / denominator);

Option<int> quotient = ParseInteger("4")
    .Bind(divisor => Divide(100, divisor));
```

Use `Result<TSuccess, TFailure>` when callers need to know why an expected
operation failed. `Bind` composes success-dependent work and short-circuits on
the first failure. `Select` transforms a success; `MapError` adapts its failure
type:

```csharp
static Result<int, string> ParseInteger(string text) =>
    int.TryParse(text, out int value)
        ? success(value)
        : failure("Expected an integer.");

static Result<int, string> RequirePositive(int value) =>
    value > 0
        ? success(value)
        : failure("Expected a positive number.");

Result<int, string> result = ParseInteger("42")
    .Bind(RequirePositive)
    .Select(value => value * 2)
    .MapError(error => $"Invalid input: {error}");
```

Use `Apply` when the function and its input are independent computations.
`Option` short-circuits on absence, and `Result` keeps its fail-fast behavior:

```csharp
Result<Func<int, string>, string> format = success((int id) => $"Product {id}");
Result<int, string> productId = success(42);

Result<string, string> label = format.Apply(productId);
```

For independent validations, `Validation<T, TError>` accumulates errors in
order instead of stopping at the first one. This is intentionally Applicative,
not monadic: a later check can run even when an independent earlier check fails.

```csharp
Validation<Func<string, Func<string, string>>, string> makeFullName =
    success((string first) => (string last) => $"{first} {last}");
Validation<string, string> firstName = failure("First name is required.");
Validation<string, string> lastName = failure("Last name is required.");

Validation<string, string> fullName =
    makeFullName.Apply(firstName).Apply(lastName);
```

`SelectMany` is also available for LINQ query syntax. This is useful when a
computation reads several values and a final projection combines them; it uses
the same short-circuiting behavior as fluent `Bind`:

```csharp
static Result<int, string> Divide(int numerator, int denominator) =>
    denominator == 0
        ? failure("Division by zero.")
        : success(numerator / denominator);

var calculation =
    from numerator in ParseInteger("100")
    from denominator in ParseInteger("4")
    from quotient in Divide(numerator, denominator)
    select quotient;
```

Query syntax also composes asynchronous steps. Any `from` clause may be a plain
`Option`/`Result`, a `Task` of one, or a `ValueTask` of one; the query produces a
`ValueTask` and stops at the first absent value or failure without running later
steps. A query whose steps complete synchronously allocates nothing beyond its own
lambdas:

```csharp
var receipt = await (from amount in ParseInteger(input)        // Result
                     from balance in accounts.DebitAsync(amount) // Task<Result>
                     from email in mailer.ConfirmAsync(balance)  // ValueTask<Result>
                     select new Receipt(balance, email));
```

Use `AsErrorResult()` when a pipeline should compose on failures instead of
successes, for example to add context or recover. Convert between `Option<T>`
and `Result<T, Unit>` when absence is the only failure information required.
Convert a `Validation<TSuccess, TValidationError>` with `ToResult()` once gathering
finishes, so the accumulated errors travel as one failure value through the
sequential steps that follow.

### Async methods over options and results

`await` works as do-notation too. Inside `async Option<T>`, awaiting an option
unwraps its value, and an absent one ends the method with `None`; `await none;` ends
it explicitly. The method runs synchronously:

```csharp
async Option<string> ShippingLabel(int customerId)
{
    var customer = await directory.Find(customerId);   // Option<Customer>
    var address = await customer.DefaultAddress;       // Option<Address>
    if (address.Country != "GB") await none;
    return $"{customer.Name}, {address.Postcode}";
}
```

C# accepts only task-like types with one type parameter, so `async Result<T, E>`
cannot be written. Fix the failure type in a struct of your own and the bundled
generator completes it:

```csharp
[AsyncResult<CustomerError>]
public readonly partial struct Registration<T>;

async Registration<Customer> Register(NewCustomer candidate)
{
    var email = await Email.Parse(candidate.Email);    // Result<Email, CustomerError>
    if (directory.Contains(email)) await failure(new AlreadyRegistered(email));
    return directory.Add(email);
}
```

`Registration<T>` is a union over `Result<T, CustomerError>`'s `Success` and
`Failure` cases, converts to and from that result implicitly, and can itself be
awaited. It has `Select`, `Bind`, and `SelectMany`, so it composes in query syntax
with itself, with plain results, and with `Task` and `ValueTask` steps, without
allocating beyond its lambdas.

To await tasks as well, return a `ValueTask` and name the builder on the method.
`Unwrap()` waits for a task and then unwraps the option or result it produced, in one
`await` and without allocating:

```csharp
[AsyncMethodBuilder(typeof(ShortCircuitMethodBuilder<>))]
async ValueTask<Result<Receipt, CheckoutError>> CheckoutAsync(Order order)
{
    var valid = await Validate(order);
    var total = await inventory.ReserveAsync(valid.Sku, valid.Quantity).Unwrap();
    var payment = await payments.ChargeAsync(valid.Customer, total).Unwrap();
    return success(new Receipt(payment, total));
}
```

An absent or failed await throws a `ShortCircuitException` that the method's builder
turns back into `None` or the failure, so `finally` blocks and `using` declarations
run as the method unwinds. Methods that finish allocate nothing in Release builds;
a short-circuit allocates its exception (about 300 bytes) and costs an exception
throw, so on a hot path where failure is common, prefer query syntax. Three
analyzers keep the exception inside the method: `LSF0003` reports an await whose
method cannot return its absent or failed case, `LSF0004` a `catch` that would
swallow it (filter with `when (e is not ShortCircuitException)`), and `LSF0005` a
synchronous method that awaits a task, including through `Unwrap()`.

`Option`, `Result`, `Validation`, `Program`, and generated result types implement
`System.Runtime.CompilerServices.IUnion`, as `union` declarations do, so code that
holds only an `object`, such as a logger, can read the active case with
`value is IUnion u ? u.Value : value`. It does not make case patterns match a boxed
union; no union supports that.

### Programs and instruction sets

`Program<TOp, T>` is a program over an instruction set you declare: the free
(operational) monad. Query syntax writes the program; an interpreter decides what
each instruction means. The same program can run against a terminal, a database, a
scripted test double, or a tracer, and it can be stepped one instruction at a time.

Declare each instruction with the type its interpreter answers with, gather them in
a union, and mark a static partial class to hold the generated instruction set:

```csharp
public sealed record Say(string Text) : IInstruction<Unit>;
public sealed record Ask(string Prompt) : IInstruction<string>;
public sealed record Pick(int Max) : IInstruction<int>;
public union GameOp(Say, Ask, Pick);

[Instructions<GameOp>]
public static partial class Game;
```

The generator writes `Game.say`, `Game.ask`, `Game.pick`, and `Game.pure`, each
returning a `Program<GameOp, T>`, plus `Game.IHandler` and `Game.IAsyncHandler` with
one typed `Handle` method per instruction, and `Run` and `RunAsync` extensions that
switch over the instructions exhaustively. With `using static Game;` a program reads
as a script, and a loop is a recursive program:

```csharp
static Program<GameOp, int> Guess(int secret, int attempt) =>
    from text in ask($"Guess #{attempt}:")
    from guesses in int.TryParse(text, out var guess) && guess == secret
        ? from _ in say("Yes!") select attempt
        : from _ in say("No.") from more in Guess(secret, attempt + 1) select more
    select guesses;

sealed class ConsoleHost : Game.IHandler
{
    public Unit Handle(Say say) { Console.WriteLine(say.Text); return Unit.Value; }
    public string Handle(Ask ask) => Console.ReadLine() ?? "";
    public int Handle(Pick pick) => Random.Shared.Next(1, pick.Max + 1);
}

var guesses = (from secret in pick(100) from n in Guess(secret, 1) select n).Run(new ConsoleHost());
```

A program is itself a union of `Done(value)` and `Pending(instruction, next)`, so an
interpreter can also be a hand-written loop, and `next.Resume(answer)` can be called
more than once to replay or fork a program. Programs run in constant stack space
however many instructions they run. Finished programs and lifted instructions do not
allocate; each pending step allocates its continuation, and a value-typed answer is
boxed once on its way through. Interpreters that answer with `object`
(`program.Run(op => ...)`) also work without the generator.

### Monad transformers

A program whose steps can fail is two monads, one inside the other:
`Program<RunbookOp, Result<string, string>>`. Query syntax over it binds only the
program, so every step has to look inside the result and decide by hand whether to
carry on, and each check nests the rest of the script one level deeper. Monads do not
compose in general, but a result or option inside any other monad does: the pair is a
monad transformer, `ExceptT` and `MaybeT` in Haskell, `EitherT` and `OptionT` in Scala's
Cats. Declare one and the bundled generator writes it, binding both layers:

```csharp
[MonadTransformer]
public readonly partial record struct Script<T>(Program<RunbookOp, Result<T, string>> Value);

Script<string> Release(string tag) =>
    from tests in run("dotnet test")                            // a program step, which cannot fail
    from passed in Require(tests.Succeeded, "tests failed")     // a Script<Unit>, which may
    from approved in approve($"Tag and push {tag}?")
    from yes in Require(approved, "the operator said no")
    from pushed in run($"git push origin {tag}")                // never runs after a failure
    select tag;

Script<Unit> Require(bool condition, string reason) =>
    condition ? Script<Unit>.Return(Unit.Value) : Script<Unit>.Failure(reason);

var outcome = Release("v1.4.0").Value.Run(new DryRun());       // Result<string, string>
```

Each `from` may be a step of the transformer type, of the outer monad (a program step,
lifted as if it cannot fail), or of the inner one (a plain `Result`). The first
failure skips every later instruction. The value is still a program: run it with any
interpreter, or step it and resume a continuation more than once.

C# cannot abstract over type constructors, so there is no single generic transformer
type; the generator writes one per declaration. The wrapped type is
`Outer<Inner<T>>`:

- **Inner** is `Option<T>` or `Result<T, E>`. Their short-circuit composes under any
  outer monad, so an absent or failed value stops the computation at that point.
- **Outer** is any type with query operators (`Select`, and `SelectMany` with a
  projection) in scope where the struct is declared. The generator knows how to wrap a
  plain value in `Program`, `Option`, and `Result`; for any other outer monad, declare
  `private static Outer<TPure> Pure<TPure>(TPure value)` on the struct.

The generated type has `Return`, `Lift`, `Failure` (or `None()` for an option),
`Select`, `Bind`, and `SelectMany` over all three kinds of step, and converts to and
from the wrapped type, from a plain inner value, and from the prelude's `success`,
`failure`, and `none`.

Over `Program`, the library builds the early stop into the program's own steps: each
step holds your delegates and checks the result itself, and lifting an instruction
allocates nothing. Running a two-step query allocates 344 bytes, against 272 for the
same query on a program that cannot fail; the difference is the result boxed between
steps. A failure before the first instruction allocates nothing. Over any other outer
monad, each step allocates the closure it hands that monad's query operators. See
[`examples/Runbook`](examples/Runbook).

### ASP.NET Core minimal APIs

The core package deliberately does not choose HTTP status codes for your
domain. Map each domain failure to an HTTP response at the endpoint boundary:

```csharp
using LondoSpark.Func;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using static LondoSpark.Func.Prelude;
using static LondoSpark.Func.Result<Product, ProductNotFound>;

var app = WebApplication.CreateBuilder(args).Build();
app.MapGet("/products/{id:int}", (int id) => ToHttpResult(FindProduct(id)));
app.Run();

static Result<Product, ProductNotFound> FindProduct(int id) =>
    id == 42
        ? success(new Product(id, "Answer"))
        : failure(new ProductNotFound());

static Results<Ok<Product>, NotFound> ToHttpResult(
    Result<Product, ProductNotFound> result) =>
    result switch
    {
        Success(var product) => TypedResults.Ok(product),
        Failure => TypedResults.NotFound()
    };

public sealed record Product(int Id, string Name);
public readonly record struct ProductNotFound;
```

This keeps `Result` independent of ASP.NET Core and makes the domain-to-HTTP
policy visible. `LondoSpark.Func.AspNetCore` supplies the shorthand for the shapes
every API repeats — `ToHttpResult()` is an option's `200`/`404`, a result's `200`
plus your failure handler, and a validation's `200`/field-keyed `400` — without
choosing an error policy for you.

### Blazor components

Components can keep loading, success, and expected failure explicit using
`Option<Result<...>>`. This example assumes `ProductService.FindAsync` returns
`Task<Result<Product, ProductNotFound>>`:

```razor
@page "/products/{ProductId:int}"
@using LondoSpark.Func
@using static LondoSpark.Func.Option<LondoSpark.Func.Result<Shop.Product, Shop.ProductNotFound>>
@using static LondoSpark.Func.Result<Shop.Product, Shop.ProductNotFound>
@using static LondoSpark.Func.Prelude
@inject ProductService Products

<p role="status">@ProductStatus</p>

@code {
    [Parameter] public int ProductId { get; set; }

    private Option<Result<Product, ProductNotFound>> _productResult = none;

    private string ProductStatus => _productResult switch
    {
        None => "Loading product...",
        Some(Success(var product)) => $"Product: {product.Name}",
        Some(Failure) => "Product not found."
    };

    protected override async Task OnParametersSetAsync() =>
        _productResult = some(await Products.FindAsync(ProductId));
}
```

The component owns the user-facing presentation while the service communicates
success or an expected domain failure. These examples use the core API directly;
the core package has no ASP.NET Core or Blazor dependency, and
`LondoSpark.Func.AspNetCore` supplies the endpoint shorthand shown earlier.

The public API is documented with XML comments. IDEs show these descriptions
for library symbols, and the generated XML documentation ships in the NuGet
package.

### F# union mirrors

A union that crosses the C#/F# boundary gets a hand-written C# mirror and
generated conversions. A union that is used on one side only needs neither.

```csharp
// F# side: type Preference = Like | Curious | Dislike
[MirrorFSharpUnion(typeof(Shop.Domain.Preference))]
public union Preference(Like, Curious, Dislike);

var domain = liked.ToFSharp();      // Shop.Domain.Preference
var mirror = domain.FromFSharp();   // Preference
```

The generator checks the two declarations against each other and fails the build
when they disagree, so a case cannot be forgotten or invented. Two F# cases with
the same payload type stay distinct, because the tag is the discriminator and
the case type is the name. An F# `option` payload crosses as `Option<T>` rather
than a nullable payload. Conversion switches on the F# tag: no reflection, and
a nullary conversion allocates nothing. See
[`docs/union-mirroring.md`](docs/union-mirroring.md) for the supported subset and
the full diagnostic list.

## Create a NuGet package

The project is licensed under the MIT License. See [LICENSE](LICENSE).

```sh
dotnet pack src/LondoSpark.Func/LondoSpark.Func.csproj --configuration Release
dotnet pack src/LondoSpark.Func.FSharp/LondoSpark.Func.FSharp.csproj --configuration Release
dotnet pack src/LondoSpark.Func.Json/LondoSpark.Func.Json.csproj --configuration Release
dotnet pack src/LondoSpark.Func.AspNetCore/LondoSpark.Func.AspNetCore.csproj --configuration Release
```

These create packages under each project's `bin/Release` directory. The GitHub
Actions workflow builds and tests the solution, then uploads all four packages as a
workflow artifact; it does not publish to NuGet.org.

## Contributing

AI-assisted contributions are welcome. This is a personal project with no Code
of Conduct; the maintainer decides which pull requests to accept and may
decline contributions at their discretion.
