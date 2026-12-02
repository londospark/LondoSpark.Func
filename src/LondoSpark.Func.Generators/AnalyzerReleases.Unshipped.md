### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
LSF0100 | Usage | Error | An instruction set is declared on a top-level, non-generic static partial class
LSF0101 | Usage | Error | An instruction set is a union
LSF0102 | Usage | Error | Every instruction names one result type
LSF0103 | Usage | Error | An async result type is a top-level partial struct with one unconstrained type parameter
LSF0104 | Usage | Error | A monad transformer is a partial record struct wrapping Outer<Option<T>> or Outer<Result<T, E>>
LSF0105 | Usage | Error | A monad transformer over an unknown outer monad declares Pure
LSF0106 | Usage | Error | A union mirror is a value-type union declaration
LSF0107 | Usage | Error | The project mirrors an F# union, so it references FSharp.Core
LSF0108 | Usage | Error | An option payload converts through LondoSpark.Func.FSharp
LSF0110 | Usage | Error | The type a mirror names is an F# union
LSF0111 | Usage | Error | A mirror declares every F# case
LSF0112 | Usage | Error | A mirror declares no case the F# union lacks
LSF0113 | Usage | Error | A mirror case has the F# case's payload
LSF0114 | Usage | Error | A mirrored payload is not nullable
LSF0115 | Usage | Error | A recursive union cycle is broken by a reference-typed case
LSF0116 | Usage | Error | A mirrored union does not represent a case as null
LSF0117 | Usage | Error | A mirrored union does not define custom equality or comparison
LSF0118 | Usage | Error | A mirrored F# union is a public, reference-type, non-generic union
LSF0119 | Usage | Warning | A single-case union cites a record mirror instead
LSF0120 | Usage | Warning | A unit payload cites a nullary case instead
