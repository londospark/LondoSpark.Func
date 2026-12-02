using System.Threading.Tasks;

using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

using static LondoSpark.Func.Prelude;

namespace LondoSpark.Func.Tests.GeneratorShapes
{
    namespace Flow
    {
        // Resolves relative to the enclosing namespaces, so the generated file must repeat it at this depth.
        using Scripting;

        /// <summary>A transformer declared under a relative using, whose type parameter shares a generated method's name.</summary>
        [MonadTransformer]
        public readonly partial record struct Checked<TOut>(Program<ConsoleOp, Result<TOut, string>> Value);

        /// <summary>An option transformer whose type parameter shares the name of the generated Pure's.</summary>
        [MonadTransformer]
        public readonly partial record struct Maybe<TPure>(Program<ConsoleOp, Option<TPure>> Value);
    }

    /// <summary>An async result type whose type parameter shares a generated method's name.</summary>
    [AsyncResult<string>]
    public readonly partial struct Attempt<TOut>;

    /// <summary>Declarations the generators once wrote uncompilable code for.</summary>
    public sealed class GeneratorShapeTests
    {
        [Test]
        public async Task ATransformerUnderANamespaceRelativeUsingComposes()
        {
            var sum = from first in Flow.Checked<int>.Return(1)
                      from second in Flow.Checked<int>.Return(2)
                      select first + second;
            var failed = from first in Flow.Checked<int>.Return(1)
                         from second in Flow.Checked<int>.Failure("no")
                         select first + second;

            await Assert.That(sum.Value.Run(static _ => null)).IsEqualTo(Result.Return<int, string>(3));
            await Assert.That(failed.Value.Run(static _ => null)).IsEqualTo(Result.Failure<int, string>("no"));
        }

        [Test]
        public async Task AnOptionTransformerWithAClashingTypeParameterComposes()
        {
            var present = Flow.Maybe<int>.Return(2).Select(static value => value * 2);
            var absent = Flow.Maybe<int>.None().Bind(static value => Flow.Maybe<int>.Return(value));

            await Assert.That(present.Value.Run(static _ => null)).IsEqualTo(Option.Return(4));
            await Assert.That(absent.Value.Run(static _ => null)).IsEqualTo(Option.Empty<int>());
        }

        [Test]
        public async Task AnAsyncResultTypeWithAClashingTypeParameterComposes()
        {
            var doubled = Increment(1).Select(static value => value * 2).Bind(Increment);

            await Assert.That(doubled.AsResult()).IsEqualTo(Result.Return<int, string>(5));
            await Assert.That(Increment(-1).AsResult()).IsEqualTo(Result.Failure<int, string>("negative"));
        }

        private static async Attempt<int> Increment(int value)
        {
            if (value < 0)
                await failure("negative");

            return await Result.Return<int, string>(value + 1);
        }
    }
}
