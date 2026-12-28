using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Проверка запуска консольного примера с перенаправлением вывода.</summary>
public sealed class HostCommandTests
{
    /// <summary>Демонстрация соблюдает заданное время и печатает итог один раз.</summary>
    [Fact]
    public async Task RedirectedDemoHonorsItsDurationAndPrintsOneReport()
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "ArduionoGamepad.Host.exe"))
            {
                ArgumentList = { "--demo", "--seconds", "1" },
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };
        Assert.True(process.Start());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var read = process.StandardOutput.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);
        string report = await read;
        Assert.Equal(0, process.ExitCode);
        Assert.Single(Regex.Matches(report, "Итог сеанса"));
        Assert.Contains("Истёк лимит времени", report);
        Assert.Contains("Удержаний после остановки 0", report);
        var duration = Regex.Match(report, @"Работа (\d+,\d+) с");
        Assert.True(duration.Success, report);
        double seconds = double.Parse(duration.Groups[1].Value, CultureInfo.GetCultureInfo("ru-RU"));
        Assert.True(seconds >= 0.8, report);
    }
}
