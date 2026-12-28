using ArduionoGamepad.Core.Patterns;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Проверка разбора учебных массивов без обращения к приложениям.</summary>
public sealed class PatternScannerTests
{
    // Небольшой набор для проверки совпадений.
    private static ReadOnlySpan<byte> Sample => [0xAB, 0x10, 0xFF, 0x00, 0xAB, 0xEF];

    /// <summary>Учитываются только полные байты.</summary>
    [Theory]
    [InlineData("ab 10", 0)]
    [InlineData("\tAB ?? fF\n", 0)]
    [InlineData("?? 00 ??", 2)]
    [InlineData("ab ??", 0)]
    [InlineData("?? ??", 0)]
    [InlineData("00 AB ef", 3)]
    [InlineData("EF", 5)]
    [InlineData("FF AB", -1)]
    [InlineData("AB 10 FF 00 AB EF ??", -1)]
    public void MatchesOnlyWholeBytes(string pattern, int expected) =>
        Assert.Equal(expected, PatternScanner.Find(Sample, Signature.Parse(pattern)));

    /// <summary>Недопустимые элементы образца отклоняются.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(" \n")]
    [InlineData("?")]
    [InlineData("?0")]
    [InlineData("ABCD")]
    [InlineData("AC, BB")]
    [InlineData("GG")]
    [InlineData("0x10")]
    public void RejectsUnknownTokens(string pattern) =>
        Assert.Throws<FormatException>(() => Signature.Parse(pattern));

    /// <summary>Пересечения различимы, позиция в начале отличается от отсутствия совпадения.</summary>
    [Fact]
    public void DetectsOverlapsAndDistinguishesMissingFromFirst()
    {
        var signature = Signature.Parse("01 ?? 01");
        Assert.Equal(-1, PatternScanner.FindUnique([], signature));
        Assert.Equal(0, PatternScanner.FindUnique([1, 2, 1], signature));
        Assert.Throws<InvalidDataException>(() => PatternScanner.FindUnique([1, 2, 1, 2, 1], signature));
    }
}
