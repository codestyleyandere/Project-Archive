using System.Text;
using ArduionoGamepad.Core.Diagnostics;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Проверки переноса ручного снимка персонажа без исполнения кода.</summary>
public sealed class CharacterSnapshotTests : IDisposable
{
    private const string Row = "AGP1~1798378932~5.4.8.18414~Лира~Паладин~Воздаяние~39~Нефритовый лес~820~1000~MANA~65~100";
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, $"snapshot-{Guid.NewGuid():N}");
    // Создаёт временный файл с содержимым для импорта.
    private string Save(string text, string name = CharacterSnapshot.AddOnFile)
    {
        Directory.CreateDirectory(_root);
        string path = Path.Combine(_root, name);
        File.WriteAllText(path, text, Encoding.UTF8);
        return path;
    }

    /// <summary>Вставка строки и чтение файла дают одинаковый результат, пример помечен отдельно.</summary>
    [Fact]
    public void CopiedStringAndSavedVariablesMatchAndOnlyTheExampleIsDemo()
    {
        var pasted = CharacterSnapshot.Parse(Row + "\r\n");
        Assert.Equal("Лира", pasted.Character);
        Assert.Equal(1798378932L, pasted.CapturedAt.ToUnixTimeSeconds());
        Assert.Equal(39, pasted.Level);
        Assert.Equal(820, pasted.Health);
        Assert.Equal(65, pasted.Power);
        Assert.False(pasted.IsExample);
        Assert.Equal(pasted with { IsExample = true }, CharacterSnapshot.Example());
        string saved = "\r\nArduionoGamepadSnapshot = \"" + Row + "\"\r\n";
        string path = Save(saved);
        Assert.Equal(pasted, CharacterSnapshot.FromFile(path));
        Assert.Equal(saved, File.ReadAllText(path));
        Assert.Equal(pasted, CharacterSnapshot.FromFile(Save(Row, "снимок.txt")));
        Assert.Equal(pasted with { IsExample = true }, CharacterSnapshot.Parse(Row.Replace("AGP1", "AGP1-DEMO")));
    }

    /// <summary>Пустой ресурс и неизвестная специализация различимы.</summary>
    [Fact]
    public void EmptyResourceAndUnavailableSpecHaveExplicitMeanings()
    {
        var sample = CharacterSnapshot.Parse(Row.Replace("Воздаяние", "—").Replace("MANA~65~100", "—~0~0"));
        Assert.Equal("—", sample.Specialization);
        Assert.Equal(0, sample.MaxPower);
    }

    /// <summary>Выход за допустимые границы не исправляется молча.</summary>
    [Theory]
    [InlineData("AGP1", "AGP2")]
    [InlineData("1798378932", "0")]
    [InlineData("1798378932", "-1")]
    [InlineData("1798378932", "999999999999999999")]
    [InlineData("5.4.8.18414", "5.4.8")]
    [InlineData("Лира", "")]
    [InlineData("Лира", "x\u202Efoo")]
    [InlineData("Лира", "a\nb")]
    [InlineData("Лира", "~")]
    [InlineData("~39~", "~0~")]
    [InlineData("~39~", "~256~")]
    [InlineData("820", "99999")]
    [InlineData("820", "-1")]
    [InlineData("~1000~", "~0~")]
    [InlineData("~65~", "~101~")]
    public void InvalidFieldsAreNeverClampedToAValidSnapshot(string before, string after) =>
        Assert.Throws<InvalidDataException>(() => CharacterSnapshot.Parse(Row.Replace(before, after)));

    /// <summary>Импорт отклоняет код, чужой формат и повторные присваивания.</summary>
    [Fact]
    public void RejectsLuaCodeOtherFilesAndMoreThanOneAssignment()
    {
        string line = $"ArduionoGamepadSnapshot = \"{Row}\"";
        foreach (string text in new[] { line + "\n" + line, line + "\nprint(1)", "return '" + Row + "'",
                                       "print('no')", new string('я', 2500), Row })
            Assert.Throws<InvalidDataException>(() => CharacterSnapshot.FromFile(Save(text)));
        Assert.Throws<InvalidDataException>(() => CharacterSnapshot.FromFile(Save(line, "Other.lua")));
        Assert.Throws<InvalidDataException>(() => CharacterSnapshot.FromFile(@"\\remote\a\sample.txt"));
        Assert.Throws<InvalidDataException>(() => CharacterSnapshot.FromFile("local.txt"));
        Assert.Throws<InvalidDataException>(() => CharacterSnapshot.Parse(new string('x', 4097)));
        var path = Save(line);
        File.WriteAllBytes(path, [0xC3, 0x28]);
        Assert.Throws<InvalidDataException>(() => CharacterSnapshot.FromFile(path));
    }

    /// <summary>Убирает временные данные этой проверки.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
