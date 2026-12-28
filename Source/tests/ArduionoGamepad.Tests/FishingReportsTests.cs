using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Model;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Создание отдельных отчётов для завершённых примеров рыбалки.</summary>
public sealed class FishingReportsTests : IDisposable
{
    private readonly string _directory = Path.Combine(AppContext.BaseDirectory, $"fishing-{Guid.NewGuid():N}");

    /// <summary>Повторная запись сохраняет один отчёт на каждый сеанс.</summary>
    [Fact]
    public void SavingIsIdempotentButSeparateSessionsHaveSeparateFiles()
    {
        var plan = new FishingPlan(CharacterProfiles.Create("Искра"));
        var report = FishingTrial.Run(plan);
        string first = FishingReports.Save(_directory, report);
        Assert.Equal(first, FishingReports.Save(_directory, report));
        Assert.Single(Directory.GetFiles(_directory, "*", SearchOption.AllDirectories));
        string second = FishingReports.Save(_directory, FishingTrial.Run(plan));
        Assert.NotEqual(first, second);
        Assert.Equal(2, Directory.GetFiles(_directory, "*", SearchOption.AllDirectories).Length);
        Assert.Throws<IOException>(() => FishingReports.Save(_directory, report with { Character = "Чужой" }));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp", SearchOption.AllDirectories));
        using var json = JsonDocument.Parse(File.ReadAllBytes(first));
        var root = json.RootElement;
        Assert.True(root.GetProperty("isDemo").GetBoolean());
        Assert.Equal("Искра", root.GetProperty("character").GetString());
        Assert.Equal(5, root.GetProperty("casts").GetInt32());
        var result = root.GetProperty("result");
        Assert.Equal(3, result.GetProperty("collected").GetInt32());
        Assert.Equal(30d, result.GetProperty("perActiveHour").GetDouble());
        var session = result.GetProperty("session");
        Assert.Equal("00:06:00", session.GetProperty("active").GetString());
        Assert.Equal("00:02:00", session.GetProperty("paused").GetString());
        Assert.Single(session.GetProperty("entries").EnumerateArray(),
            e => e.GetProperty("kind").GetString() == "Stop");
    }

    /// <summary>Команда использует сохранённый выбор и отбрасывает ошибочный отчёт.</summary>
    [Fact]
    public async Task PublishedCommandUsesTheSavedSelectionAndDoesNotCreateInvalidReports()
    {
        // Отдельная папка исключает пересечение файлов даже при параллельном запуске тестов.
        Directory.CreateDirectory(_directory);
        foreach (string file in new[] { "ArduionoGamepad.Host.exe", "ArduionoGamepad.Host.dll", "ArduionoGamepad.Host.deps.json",
                     "ArduionoGamepad.Host.runtimeconfig.json", "ArduionoGamepad.Core.dll" })
            File.Copy(Path.Combine(AppContext.BaseDirectory, file), Path.Combine(_directory, file));

        await Run(0, "--profiles", "fishing", "--character", "Искра", "--profile", "2");
        string profiles = Path.Combine(_directory, "Data", "profiles.json");
        byte[] original = File.ReadAllBytes(profiles);
        string command = await Run(0, "--fishing");
        Assert.Contains("Искра · Борейская тундра · Побережье", command);
        Assert.Contains("Нужная рыба · 3 из 3", command);
        Assert.Contains("Нужных рыб в час · 30", command);
        Assert.Contains("Причина остановки · Цель достигнута", command);
        Assert.Contains("Работа 00:06:00 · Пауза 00:02:00", command);
        string reports = Path.Combine(_directory, "Data", "Reports");
        Assert.Single(Directory.GetFiles(reports));
        Assert.Contains("Нет данных", await Run(0, "--fishing", "--free", "unknown"));
        Assert.Contains("Достигнут резерв", await Run(0, "--fishing", "--free", "4", "--reserve", "2"));
        Assert.Contains("Истёк лимит времени", await Run(0, "--fishing", "--minutes", "5"));
        Assert.Contains("Нет наживки", await Run(0, "--fishing", "--bait", "0"));
        Assert.Contains("Удочка потеряна", await Run(0, "--fishing", "--rod-loss"));
        await Run(2, "--fishing", "--goal", "0");
        await Run(2, "--fishing", "--minutes", "-3");
        await Run(2, "--fishing", "--free", "12", "--free", "13");
        await Run(2, "--fishing", "--reserve");
        await Run(0, "--fishing", "--help");
        Assert.Equal(6, Directory.GetFiles(reports).Length);
        Assert.Equal(original, File.ReadAllBytes(profiles));
    }

    // Запускает проверяемую команду в изолированном каталоге.
    private async Task<string> Run(int code, params string[] args)
    {
        var start = new ProcessStartInfo(Path.Combine(_directory, "ArduionoGamepad.Host.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string argument in args)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var stdout = process.StandardOutput.ReadToEndAsync(limit.Token);
        var stderr = process.StandardError.ReadToEndAsync(limit.Token);
        await process.WaitForExitAsync(limit.Token);
        string text = await stdout;
        string error = await stderr;
        Assert.True(code == process.ExitCode, $"{text}\n{error}");
        return text;
    }

    /// <summary>Очищает тестовые отчёты.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
