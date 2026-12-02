using System.Threading.Tasks;

using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace LondoSpark.Func.Tests.InstructionDefaults;

public enum Gear
{
    Reverse = -1,
    Neutral,
    Forward,
}

/// <summary>Defaults whose metadata value is not a literal of the parameter's type.</summary>
public sealed record Drive(
    float Throttle = 0.5f,
    double Ratio = 2.5,
    decimal Toll = 1.25m,
    Gear Gear = Gear.Forward,
    Gear? Fallback = Gear.Reverse,
    double Limit = double.PositiveInfinity,
    char Signal = 'x') : IInstruction<string>;

public union CarOp(Drive);

[Instructions<CarOp>]
public static partial class Car;

/// <summary>The generated constructors repeat the case's defaults, which used to stop them compiling.</summary>
public sealed class InstructionDefaultsTests
{
    [Test]
    public async Task GeneratedConstructorsKeepEveryDefault()
    {
        var program = Car.drive();

        await Assert.That(program.TryGetValue(out Program<CarOp, string>.Pending pending)).IsTrue();
        await Assert.That(pending.Instruction is Drive drive && drive == new Drive()).IsTrue();
    }
}
