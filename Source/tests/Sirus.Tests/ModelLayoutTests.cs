using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sirus.Core.Model;
using Xunit;

namespace Sirus.Tests;

public sealed class ModelLayoutTests
{
    [Fact]
    public void ManagedAndNativeSizesMatch()
    {
        VerifySize<WoWGuid>(8);
        VerifySize<Vec3>(12);
        VerifySize<Aura>(12);
        VerifySize<UnitSnapshot>(40);
    }

    private static void VerifySize<T>(int expected) where T : unmanaged
    {
        Assert.Equal(expected, Unsafe.SizeOf<T>());
        Assert.Equal(expected, Marshal.SizeOf<T>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<T>());
    }

    [Fact]
    public void FieldOrderAndPackingAreStable()
    {
        CheckOffsets<Vec3>(("X", 0), ("Y", 4), ("Z", 8));
        CheckOffsets<Aura>(("SpellId", 0), ("Stacks", 4), ("RemainingMs", 8));
        CheckOffsets<UnitSnapshot>(("Guid", 0), ("Position", 8), ("Facing", 20), ("Health", 24),
            ("MaxHealth", 28), ("Power", 32), ("MaxPower", 36));
    }

    private static void CheckOffsets<T>(params (string Field, int Expected)[] fields) where T : unmanaged
    {
        foreach (var (field, expected) in fields)
            Assert.Equal(expected, Marshal.OffsetOf<T>(field).ToInt32());
    }

    [Theory]
    [InlineData(float.MaxValue)]
    [InlineData(float.MinValue)]
    [InlineData(MathF.PI)]
    [InlineData(-MathF.PI)]
    [InlineData(-15.2f)]
    [InlineData(0)]
    public void FacingIsNormalizedAndStable(float angle)
    {
        var unit = new UnitSnapshot(new WoWGuid(ulong.MaxValue), new Vec3(1, 2, 3), angle, 2, 2, 0, 1);
        Assert.InRange(unit.Facing, -MathF.PI, MathF.PI);
        Assert.Equal(unit.Facing, Heading.Normalize(unit.Facing));
        Assert.Equal(ulong.MaxValue, unit.Guid.Raw);
    }

    [Fact]
    public void InvalidValuesAreNotSnapshots()
    {
        Assert.True(default(WoWGuid).IsEmpty);
        Assert.Equal(0.25f, Heading.Normalize(MathF.Tau + 0.25f), 5);
        Assert.Throws<ArgumentOutOfRangeException>(() => Heading.Normalize(float.NaN));
        Assert.Throws<ArgumentException>(() => new Vec3(0, 0, float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Aura(1, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new UnitSnapshot(default, default, 0, 2, 1, 0, 0));
    }
}
