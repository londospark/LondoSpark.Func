using System;
using System.Threading.Tasks;

using LondoSpark.Func.AspNetCore;
using LondoSpark.Func.FSharp;
using Microsoft.AspNetCore.Http;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace LondoSpark.Func.Tests;

/// <summary>Behaviour the core types and adapters share, so one case reads and fails the same way everywhere.</summary>
public sealed class CoreConsistencyTests
{
    [Test]
    public async Task NullPayloadsRenderAsNullInEveryUnion()
    {
        await Assert.That(Option.Return<string?>(null).ToString()).IsEqualTo("Some(null)");
        await Assert.That(Result.Return<string?, int>(null).ToString()).IsEqualTo("Success(null)");
        await Assert.That(Result.Failure<int, string?>(null).ToString()).IsEqualTo("Failure(null)");
        await Assert.That(Program.Return<int, string?>(null).ToString()).IsEqualTo("Done(null)");
    }

    [Test]
    public async Task ProgramOperationsRejectANullDelegateWhetherDoneOrPending()
    {
        var done = Program.Return<int, int>(1);
        var pending = Program.Lift<int, int>(7);

        foreach (var program in new[] { done, pending })
        {
            await Assert.That(() => program.Select<int, int, int>(null!)).Throws<ArgumentNullException>();
            await Assert.That(() => program.Bind<int, int, int>(null!)).Throws<ArgumentNullException>();
            await Assert.That(() => program.SelectMany<int, int, int, int>(null!, static (a, b) => a + b)).Throws<ArgumentNullException>();
            await Assert.That(() => program.SelectMany<int, int, int, int>(static value => Program.Return<int, int>(value), null!)).Throws<ArgumentNullException>();
        }
    }

    [Test]
    public async Task AdaptersReportAZeroValueWithTheCoreMessage()
    {
#pragma warning disable LSF0001 // The zero values are the subject of this test.
        Result<int, string> result = default;
        Validation<int, ValidationError> validation = default;
#pragma warning restore LSF0001

        var core = Message(() => result.Select(static value => value));

        await Assert.That(Message(() => result.ToHttpResult(static error => TypedResults.Conflict(error)))).IsEqualTo(core);
        await Assert.That(Message(() => result.ToFSharpResult())).IsEqualTo(core);
        await Assert.That(Message(() => validation.ToHttpResult())).IsEqualTo(Message(() => validation.ToResult()));
    }

    private static string Message(Action action)
    {
        try
        {
            action();
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }

        throw new InvalidOperationException("Expected the action to throw.");
    }
}
