using Sirus.Core.Memory;
using Sirus.Core.Readers;
using Xunit;

namespace Sirus.Tests;

public sealed class OffsetsResolverTests
{
    private const string Header = "| Имя | Сигнатура | Размер | Поля | Уверенность | Статус | Дата |";
    private const string Divider = "|---|---|---|---|---|---|---|";
    private const string Demo = "| Sample | AA ?? BB | 3 | — | — | VERIFIED | — |";

    [Fact]
    public void ProjectCatalogIgnoresItsJournalAndReportsEachUnverifiedName()
    {
        var resolver = OffsetsResolver.Load();
        Assert.Contains("LocalPlayer.Guid", resolver.Names);
        Assert.DoesNotContain("Дата", resolver.Names);
        using var memory = new ProcessMemory([1]);
        memory.Dispose();
        foreach (string name in resolver.Names.Where(n => !resolver.IsVerified(n)).Append("Missing"))
        {
            var error = Assert.Throws<OffsetMissingException>(() => resolver.Resolve(name, memory));
            Assert.Equal(name, error.EntryName);
            Assert.Contains(name, error.Message);
        }
    }

    [Fact]
    public void OnlyAUniqueCompleteMatchYieldsAnAddressInTheOwnedCopy()
    {
        var resolver = OffsetsResolver.Parse([Header, Divider, Demo]);
        using var image = new ProcessMemory([0, 0xAA, 1, 0xBB]);
        Assert.True(resolver.IsVerified("Sample"));
        Assert.Equal(image.MainModuleBase + 1, resolver.Resolve("Sample", image));
        using var missing = new ProcessMemory([1, 2]);
        Assert.Throws<OffsetMissingException>(() => resolver.Resolve("Sample", missing));
        using var ambiguous = new ProcessMemory([0xAA, 1, 0xBB, 0xAA, 2, 0xBB]);
        Assert.Throws<InvalidDataException>(() => resolver.Resolve("Sample", ambiguous));
        var truncated = OffsetsResolver.Parse([Header, Divider, Demo.Replace("| 3 |", "| 4 |")]);
        Assert.Throws<OffsetMissingException>(() => truncated.Resolve("Sample", image));
    }

    [Fact]
    public void TbdNeverResolvesEvenIfBytesOrStatusLookValid()
    {
        using var memory = new ProcessMemory([0xAA, 1, 0xBB]);
        foreach (string row in new[] { Demo.Replace("VERIFIED", "TBD"), Demo.Replace("AA ?? BB", "TBD") })
        {
            var resolver = OffsetsResolver.Parse([Header, Divider, row]);
            Assert.False(resolver.IsVerified("Sample"));
            Assert.Throws<OffsetMissingException>(() => resolver.Resolve("Sample", memory));
        }
    }

    [Fact]
    public void RejectsDuplicateNamesAndMalformedTables()
    {
        Assert.Throws<FormatException>(() => OffsetsResolver.Parse([]));
        Assert.Throws<FormatException>(() => OffsetsResolver.Parse([Header, Divider, Demo, Demo]));
        Assert.Throws<FormatException>(() => OffsetsResolver.Parse([Header, Demo]));
        foreach (string invalid in new[] { "| A |", Demo.Replace("VERIFIED", "GUESS"),
                     Demo.Replace("AA ?? BB", "??"), Demo.Replace("| 3 |", "| 0 |") })
            Assert.Throws<FormatException>(() => OffsetsResolver.Parse([Header, Divider, invalid]));
    }
}
