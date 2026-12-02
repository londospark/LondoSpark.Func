using System.Threading.Tasks;

using LondoSpark.Func;
using Microsoft.FSharp.Core;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

using Domain = LondoSpark.Func.Fixtures;

namespace LondoSpark.Func.Tests.Mirroring.Options;

public readonly record struct Nickname(Option<string> name);

public readonly record struct Handle(Option<string> handle);

public readonly record struct Absent;

/// <summary>Option payloads cross as <see cref="Option{T}"/> rather than as a nullable payload.</summary>
[MirrorFSharpUnion(typeof(Domain.Aliases))]
public union Aliases(Nickname, Handle, Absent);

public sealed class OptionPayloadMirrorTests
{
    private static Domain.Aliases[] Cases() =>
    [
        Domain.Aliases.NewNickname(FSharpOption<string>.Some("x")),
        Domain.Aliases.NewNickname(FSharpOption<string>.None),
        Domain.Aliases.NewHandle(FSharpValueOption<string>.NewValueSome("y")),
        Domain.Aliases.NewHandle(FSharpValueOption<string>.ValueNone),
        Domain.Aliases.Absent,
    ];

    [Test]
    public async Task EveryOptionCaseRoundTripsBackToItself()
    {
        foreach (var expected in Cases())
        {
            var actual = expected.FromFSharp().ToFSharp();
            await Assert.That(actual.Equals(expected)).IsTrue();
        }
    }

    [Test]
    public async Task OptionAndValueOptionBothBecomeTheLibraryOption()
    {
        var nickname = Domain.Aliases.NewNickname(FSharpOption<string>.Some("x")).FromFSharp();
        var handle = Domain.Aliases.NewHandle(FSharpValueOption<string>.NewValueSome("y")).FromFSharp();
        var absent = Domain.Aliases.NewNickname(FSharpOption<string>.None).FromFSharp();

        await Assert.That(nickname is Nickname { name: Option<string>.Some }).IsTrue();
        await Assert.That(handle is Handle { handle: Option<string>.Some }).IsTrue();
        await Assert.That(absent is Nickname { name: None }).IsTrue();
    }

    [Test]
    public async Task SomeNullStaysDistinctFromNone()
    {
        var someNull = Domain.Aliases.NewNickname(FSharpOption<string>.Some(null!));
        var none = Domain.Aliases.NewNickname(FSharpOption<string>.None);

        var someNullBack = someNull.FromFSharp().ToFSharp();
        var noneBack = none.FromFSharp().ToFSharp();

        await Assert.That(someNullBack.Equals(someNull)).IsTrue();
        await Assert.That(noneBack.Equals(none)).IsTrue();
        await Assert.That(someNullBack.Equals(noneBack)).IsFalse();
    }

    [Test]
    public async Task AValueOptionNoneStaysAbsent()
    {
        var back = Domain.Aliases.NewHandle(FSharpValueOption<string>.ValueNone).FromFSharp().ToFSharp();
        await Assert.That(back.Equals(Domain.Aliases.NewHandle(FSharpValueOption<string>.ValueNone))).IsTrue();
    }
}
