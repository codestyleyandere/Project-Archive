using System.Text.Json;
using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic.Pvp;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Сохранение предпочтений PvP без смешивания с отчётами.</summary>
public sealed class PvpStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, $"pvp-{Guid.NewGuid():N}");
    // Профиль серии с нестандартными параметрами для проверки чтения.
    private static PvpProfile Saved => new("Искра", "Свет", "Мой профиль")
    {
        Mode = PvpMode.Series, Role = PvpRole.Healer, Limit = 4, AutoAccept = true,
        Map = BattleMap.Alternate, Example = MatchExample.Expiry, HonorGoal = 180
    };

    /// <summary>Настройки специализаций и отдельные отчёты не смешиваются.</summary>
    [Fact]
    public void EachSpecHasItsOwnPreferencesAndReportsAreSeparate()
    {
        var store = new PvpStore(_root);
        var empty = store.Load("Искра", "Свет", "Пример");
        Assert.False(empty.AutoAccept);
        Assert.False(Directory.Exists(_root));
        store.Save(Saved);
        var next = Saved with { Spec = "Защита", Mode = PvpMode.Coach, Rotation = null };
        store.Save(next);
        var fresh = new PvpStore(_root);
        Assert.Equal(Saved, fresh.Load("ИСКРА", "свет", null));
        Assert.Equal(next, fresh.Load("Искра", "Защита", null));
        Assert.Equal("Другое", fresh.Load("Лев", "Защита", "Другое").Rotation);
        var run = new PvpSession(Saved);
        run.ToDecision();
        var path = fresh.SaveReport(run.Report!);
        Assert.Throws<IOException>(() => fresh.SaveReport(run.Report!));
        using var data = JsonDocument.Parse(File.ReadAllBytes(path));
        Assert.True(data.RootElement.GetProperty("isDemo").GetBoolean());
        Assert.Equal(2, data.RootElement.GetProperty("matches").GetArrayLength());
        Assert.Equal(180, data.RootElement.GetProperty("honor").GetInt32());
        Assert.Single(Directory.GetFiles(_root));
        Assert.DoesNotContain("summary", File.ReadAllText(store.FilePath));
    }

    /// <summary>Параллельное редактирование не затирает второй профиль.</summary>
    [Fact]
    public void ConcurrentEditsCannotOverwriteASecondProfile()
    {
        var first = new PvpStore(_root);
        first.Load("Искра", "Свет", null);
        new PvpStore(_root).Save(Saved);
        Assert.Throws<InvalidDataException>(() => first.Save(Saved with { Limit = 1 }));
        Assert.False(first.Load("Искра", "Свет", null).AutoAccept);
        Assert.Equal(Saved, new PvpStore(_root).Load("Искра", "Свет", null));
    }

    /// <summary>Ошибочный документ остаётся без изменений.</summary>
    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"version":2,"profiles":[]}""")]
    [InlineData("""{"version":1,"profiles":[null]}""")]
    [InlineData("""{"version":1,"profiles":[{"character":"Лев","spec":"Свет","role":55}]}""")]
    [InlineData("""{"version":1,"profiles":[{"character":"Лев","spec":"Свет"},{"character":"лев","spec":"свет"}]}""")]
    public void InvalidDataIsNotOverwritten(string text)
    {
        var store = new PvpStore(_root);
        Directory.CreateDirectory(_root);
        File.WriteAllText(store.FilePath, text);
        Assert.Throws<InvalidDataException>(() => store.Save(Saved));
        Assert.Equal(text, File.ReadAllText(store.FilePath));
    }

    /// <summary>Режим и границы значений проверяются до записи.</summary>
    [Fact]
    public void LimitsAndModesAreValidatedBeforeWriting()
    {
        foreach (var profile in new[] { Saved with { Limit = 0 }, Saved with { TeamSize = 4 },
            Saved with { HonorGoal = -1 }, Saved with { Mode = (PvpMode)60 }, Saved with { Character = "" } })
        {
            Assert.Throws<InvalidDataException>(() => new PvpSession(profile));
            Assert.Throws<InvalidDataException>(() => new PvpStore(_root).Save(profile));
        }
        Assert.False(Directory.Exists(_root));
    }

    /// <summary>Убирает временные файлы этого теста.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
