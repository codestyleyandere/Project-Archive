using Sirus.Core.Patterns;
using Xunit;

namespace Sirus.Tests;

public sealed class PatternScannerTests
{
    private static ReadOnlySpan<byte> Sample => [0xAB, 0x10, 0xFF, 0x00, 0xAB, 0xEF];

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

    [Fact]
    public void DetectsOverlapsAndDistinguishesMissingFromFirst()
    {
        var signature = Signature.Parse("01 ?? 01");
        Assert.Equal(-1, PatternScanner.FindUnique([], signature));
        Assert.Equal(0, PatternScanner.FindUnique([1, 2, 1], signature));
        Assert.Throws<InvalidDataException>(() => PatternScanner.FindUnique([1, 2, 1, 2, 1], signature));
    }
}
