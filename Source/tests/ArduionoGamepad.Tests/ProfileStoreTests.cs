using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Model;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Сохранение выбора персонажа и предпочтений профессии между запусками.</summary>
public sealed class ProfileStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(AppContext.BaseDirectory, $"profiles-{Guid.NewGuid():N}");
    // Местоположение настроек внутри временной папки.
    private string FilePath => Path.Combine(_directory, "profiles.json");

    /// <summary>Чтение значений по умолчанию не пишет файл и не запускает работу.</summary>
    [Fact]
    public void ReadingDefaultsDoesNotCreateDataOrStartASession()
    {
        var defaults = new ProfileStore(_directory).Current();
        Assert.Equal("Альдор", defaults.Name);
        foreach (Profession job in Enum.GetValues<Profession>())
        {
            Assert.Equal(new ProfileChoice(1, true, false, true, true), defaults.Get(job));
            var info = ProfessionInfo.For(job);
            Assert.NotEqual(info.ProfileName(1), info.ProfileName(2));
        }
        Assert.False(Directory.Exists(_directory));
    }

    /// <summary>Выбор персонажа и профессии сохраняется независимо после перезапуска.</summary>
    [Fact]
    public void EachCharacterAndProfessionSurvivesReopeningWithoutCrossTalk()
    {
        var store = new ProfileStore(_directory);
        store.Change(profession: Profession.Mining, profile: 2, toggle: 1);
        store.Change(profession: Profession.Herbalism, profile: 2, toggle: 2);
        store.Change(profession: Profession.Fishing, profile: 2, toggle: 4);
        var reopened = new ProfileStore(_directory).Current();
        Assert.Equal(new ProfileChoice(2, false), reopened.Mining);
        Assert.Equal(new ProfileChoice(2, Second: true), reopened.Herbalism);
        Assert.Equal(new ProfileChoice(2, StopWhenFull: false), reopened.Fishing);

        var other = store.Change("  Искра ", Profession.Fishing, 1, 3);
        Assert.Equal(new ProfileChoice(Third: false), other.Fishing);
        Assert.Equal(new ProfileChoice(), other.Mining);
        Assert.Equal("Искра", new ProfileStore(_directory).Current().Name);
        Assert.Equal(reopened, store.Change("АЛЬДОР"));
        Assert.Equal(other, new ProfileStore(_directory).Change("искра"));
        Assert.Single(Directory.GetFiles(_directory));
        Assert.DoesNotContain("Running", File.ReadAllText(FilePath));
    }

    /// <summary>Неверное изменение сохраняет предыдущий файл.</summary>
    [Theory]
    [InlineData(-1, 1)]
    [InlineData(3, 1)]
    [InlineData(2, 0)]
    [InlineData(1, 5)]
    public void InvalidChangesLeaveSavedProfilesIntact(int number, int flag)
    {
        var store = new ProfileStore(_directory);
        store.Change("Тест");
        byte[] original = File.ReadAllBytes(FilePath);
        Assert.Throws<ArgumentException>(() => store.Change("Другой", Profession.Fishing, number, flag));
        Assert.Throws<ArgumentException>(() => store.Change(" "));
        Assert.Throws<ArgumentException>(() => store.Change(profile: 2));
        Assert.Equal(original, File.ReadAllBytes(FilePath));
    }

    /// <summary>Повреждённые и более новые форматы защищены от перезаписи.</summary>
    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{\"version\":2,\"current\":\"One\",\"characters\":[]}")]
    [InlineData("{\"version\":1,\"current\":\"One\",\"characters\":[null]}")]
    [InlineData("{\"version\":1,\"current\":\"One\",\"characters\":[{\"name\":\"One\"}]}")]
    public void CorruptOrFutureFormatsCannotBeOverwritten(string contents)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, contents);
        var store = new ProfileStore(_directory);
        Assert.Throws<InvalidDataException>(() => store.Change("Искра"));
        Assert.Equal(contents, File.ReadAllText(FilePath));
        Assert.Single(Directory.GetFiles(_directory));
    }

    /// <summary>Удаляет временные профили проверки.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
