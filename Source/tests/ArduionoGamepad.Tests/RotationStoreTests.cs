using ArduionoGamepad.Rotations;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Хранение, обмен и проверка пользовательских ротаций.</summary>
public sealed class RotationStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(AppContext.BaseDirectory, $"rotations-{Guid.NewGuid():N}");
    // Строит путь в отдельной папке текущей проверки.
    private string PathTo(string name) => Path.Combine(_directory, name);
    // Повторно открывает хранилище с теми же файлами.
    private RotationStore Store => new(_directory);

    /// <summary>После перезапуска профили раздельны и допускают пустой список.</summary>
    [Fact]
    public void ProfilesRemainIndependentAndCanBeEmptyAfterRestart()
    {
        var store = Store;
        Library library = store.Load("Альдор");
        Assert.False(Directory.Exists(_directory));
        var profile = library.Profile;
        var second = profile.Add(profile.Active! with { Name = "Копия" });
        second = second.Update(second.Active!.Move(1, 0).Remove(2) with { Name = "Дуэль" });
        library = library.Update(second).Open("Искра", "Свет");
        Assert.Empty(library.Profile.Rotations);
        library = library.Update(library.Profile.Add(new("Группа", []))).Open("Альдор", "Защита");
        library = library.Update(library.Profile.Add(Rotation.Example).Delete());
        store.Save(library);
        library = Store.Load("Другой");
        Assert.Null(library.Profile.Active);
        Assert.Equal("Группа", library.Open("искра", " Свет ").Profile.Active!.Name);
        var reopened = library.Open("альдор", "воздаяние").Profile;
        Assert.Equal("Дуэль", reopened.Active!.Name);
        Assert.Equal("Прерывание", reopened.Active.Rules[0].Ability);
        Assert.Equal("Защита", reopened.Rotations[0].Rules[0].Ability);
        Assert.Equal(3, reopened.Rotations[0].Rules.Length);
        Assert.Single(Directory.GetFiles(_directory));
    }

    /// <summary>Переносятся одна ротация и все вложенные и именные условия.</summary>
    [Fact]
    public void TransferContainsOnlyOneRotationWithAllNamedAndNestedConditions()
    {
        var store = Store;
        Library first = store.Load("Секретное имя");
        var group = new Group(Join.Any, [
            new Test(Metric.BuffSeconds, Compare.Greater, 2.5m, "Щит", Unit.Ally),
            new Test(Metric.Ready, Compare.Equal, 0, "Свет", Negated: true)], Negated: true);
        var rotation = Rotation.Example.Set(3,
            new("Помощь", "Ctrl+F4", Aim.Ally, Group.All(group), Enabled: false));
        store.Save(first.Update(first.Profile.Update(rotation)));
        string file = PathTo("обмен.json");
        store.Export(file, Store.Load("А").Profile.Active!);
        Assert.DoesNotContain("Секретное имя", File.ReadAllText(file));
        Rotation copy = RotationStore.Import(file);
        Rule rule = copy.Rules[3];
        Assert.False(rule.Enabled);
        Assert.Equal(Aim.Ally, rule.Aim);
        Assert.Equal("Ctrl+F4", rule.Key);
        Assert.Equal(rotation.Rules[3].When.Describe(), rule.When.Describe());
        Assert.Equal(2, rule.When.Leaves().Count());
        Assert.Throws<IOException>(() => store.Export(file, Rotation.Example));
        Assert.Throws<InvalidDataException>(() => store.Export(PathTo("rotations.json"), rotation, true));
        Assert.Equal(4, RotationStore.Import(file).Rules.Length);
        store.Export(file, Rotation.Example, overwrite: true);
        Assert.Equal(3, RotationStore.Import(file).Rules.Length);
    }

    /// <summary>Предложенное имя не позволяет выйти из локальной папки обмена.</summary>
    [Fact]
    public void ExchangeDirectoryIsLocalAndProposedNameCannotEscapeIt()
    {
        var store = Store;
        string folder = store.PrepareExchangeDirectory();
        Assert.Equal(PathTo("Exchange"), folder);
        Assert.True(Directory.Exists(folder));
        var rotation = Rotation.Example with { Name = @"..\Исцеление / БГ: тест?" };
        string path = Path.Combine(folder, RotationStore.FileNameFor(rotation));
        Assert.Equal(folder, Path.GetDirectoryName(Path.GetFullPath(path)));
        store.Export(path, rotation);
        Assert.Equal(rotation.Name, RotationStore.Import(path).Name);
        Assert.False(File.Exists(PathTo("rotations.json")));
    }

    /// <summary>Устаревшее окно и повтор имени не затирают чужую правку.</summary>
    [Fact]
    public void StaleWindowsAndDuplicateNamesDoNotOverwriteOtherChanges()
    {
        var one = Store;
        var two = Store;
        var library = one.Load("А");
        var stale = two.Load("Б");
        one.Save(library);
        Assert.Throws<IOException>(() => two.Save(stale));
        var profile = library.Profile;
        Assert.Equal("Одна цель (2)", profile.FreeName("Одна цель"));
        Assert.Throws<InvalidDataException>(() => one.Save(library.Update(
            profile.Add(Rotation.Example with { Name = "одна ЦЕЛЬ" }))));
        two.Load("А");
        one.Save(library.Update(profile.Delete()));
        Assert.Throws<IOException>(() => two.Save(stale));
        Assert.Null(Store.Load("А").Profile.Active);
        Assert.Single(Directory.GetFiles(_directory));
    }

    /// <summary>Ошибочные документы защищены от замены.</summary>
    [Theory]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("""{"version":2,"rotation":{"name":"A","rules":[]}}""")]
    [InlineData("""{"version":1,"rotation":{"name":"A","rules":[null]}}""")]
    [InlineData("""{"version":1,"rotation":{"name":"A","rules":[],"script":"x"}}""")]
    [InlineData("""{"version":1,"rotation":{"name":"A","rules":[{"ability":"X","key":"1"}]}}""")]
    public void MalformedFilesAreNeverReplaced(string json)
    {
        Directory.CreateDirectory(_directory);
        string path = PathTo("rotations.json");
        File.WriteAllText(path, json);
        var store = Store;
        Assert.Throws<InvalidDataException>(() => store.Load("А"));
        Assert.Throws<InvalidDataException>(() => RotationStore.Import(path));
        Assert.Throws<IOException>(() => store.Save(Library.Start("А")));
        Assert.Equal(json, File.ReadAllText(path));
    }

    /// <summary>У каждого поля проверяются русская подпись и допустимый диапазон.</summary>
    [Fact]
    public void EveryFieldHasARussianDisplayAndValidatedRange()
    {
        foreach (var metric in Enum.GetValues<Metric>())
        {
            var info = metric.Info();
            var test = new Test(metric, Compare.Equal, info.Max, metric.NeedsName() ? "Свет" : "");
            var rule = new Rule("Проба", "1", Aim.Current, Group.All(test));
            RotationValidation.Check(rule);
            Assert.Contains(info.Label, rule.When.Describe());
            Assert.Throws<InvalidDataException>(() => RotationValidation.Check(
                rule with { When = Group.All(test with { Value = info.Max + 1 }) }));
        }
    }

    /// <summary>Пустые группы, неподходящие цели и чрезмерная вложенность отклоняются.</summary>
    [Fact]
    public void EmptyNestedGroupsInvalidTargetsAndUnsafeDepthAreRejected()
    {
        Rule valid = Rotation.Example.Rules[0];
        Assert.Throws<InvalidDataException>(() => RotationValidation.Check(valid with { When = Group.All(Group.All()) }));
        Assert.Throws<InvalidDataException>(() => RotationValidation.Check(valid with { Aim = (Aim)200 }));
        Assert.Throws<InvalidDataException>(() => RotationValidation.Check(valid with { Key = "" }));
        Assert.Throws<InvalidDataException>(() => RotationValidation.Check(valid with { Ability = "A\nB" }));
        Group deep = valid.When;
        for (int i = 0; i < RotationValidation.MaxDepth; i++)
            deep = Group.All(deep);
        Assert.Throws<InvalidDataException>(() => RotationValidation.Check(valid with { When = deep }));
    }

    /// <summary>Удаляет тестовые ротации и файлы обмена.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
