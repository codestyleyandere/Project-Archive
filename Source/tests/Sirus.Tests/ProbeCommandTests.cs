using Sirus.Core.Readers;
using Sirus.Tools.OffsetProbe;
using Xunit;

namespace Sirus.Tests;

public sealed class ProbeCommandTests
{
    private static (int Code, string Result, string Error) Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int result = ProbeCommand.Run(args, output, error);
        return (result, output.ToString(), error.ToString());
    }

    [Fact]
    public void ReportsExactlyTheCatalogEntriesAndAnExplicitStatus()
    {
        var catalog = OffsetsResolver.Load();
        var result = Run("--status");
        Assert.Equal(Run(), result);
        Assert.Equal(catalog.Names.All(catalog.IsVerified) ? 0 : 3, result.Code);
        Assert.Empty(result.Error);
        foreach (string name in catalog.Names)
            Assert.Contains(name, result.Result);
        Assert.DoesNotContain("Журнал", result.Result);
    }

    [Fact]
    public void MissingNamesFailLoudlyAndCannotProduceAMatch()
    {
        var catalog = OffsetsResolver.Load();
        foreach (string name in catalog.Names.Where(n => !catalog.IsVerified(n)).Append("NotListed"))
        {
            var (code, result, error) = Run("--resolve", name);
            Assert.Equal(3, code);
            Assert.Contains(name, error);
            Assert.Contains(nameof(OffsetMissingException), error);
            Assert.DoesNotContain("Смещение в тестовом буфере", result);
        }
    }

    [Fact]
    public void DumpContainsTheEmbeddedFixtureOnly()
    {
        var (code, result, error) = Run("--dump");
        Assert.Equal(0, code);
        Assert.Empty(error);
        var lines = result.Split(Environment.NewLine).Where(line => line.StartsWith('+')).ToArray();
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("+0000  ", lines[0]);
        Assert.StartsWith("+0010  ", lines[1]);
        Assert.Equal(Convert.ToHexString("Sirus 5.4.8 | local test module"u8),
            string.Concat(lines.Select(line => line[7..])));
    }

    [Fact]
    public void NoExternalTargetArgumentsAreAccepted()
    {
        Assert.Equal(0, Run("--help").Code);
        Assert.Equal(2, Run("--pid", "42").Code);
        Assert.Equal(2, Run("--dump", "file.bin").Code);
        Assert.Equal(2, Run("--resolve", " ").Code);
        Assert.Equal(2, Run("--resolve").Code);
        Assert.Equal(2, Run("--status", "--dump").Code);
    }
}
