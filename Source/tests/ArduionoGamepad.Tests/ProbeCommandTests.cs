using ArduionoGamepad.Core.Readers;
using ArduionoGamepad.Tools.OffsetProbe;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Проверка ограничений учебной утилиты на встроенном примере.</summary>
public sealed class ProbeCommandTests
{
    // Собирает результат и вывод локальной команды для проверки.
    private static (int Code, string Result, string Error) Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int result = ProbeCommand.Run(args, output, error);
        return (result, output.ToString(), error.ToString());
    }

    /// <summary>Каждое имя каталога получает явный статус.</summary>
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

    /// <summary>Неизвестное имя приводит к ошибке без ложного совпадения.</summary>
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

    /// <summary>Сохранённый образ содержит только встроенный пример.</summary>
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
        Assert.Equal(Convert.ToHexString("ArduionoGamepad | test module"u8),
            string.Concat(lines.Select(line => line[7..])));
    }

    /// <summary>Запрос на работу со сторонним процессом отклоняется.</summary>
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
