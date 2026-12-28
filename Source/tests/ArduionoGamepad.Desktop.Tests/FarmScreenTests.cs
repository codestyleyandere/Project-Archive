using ArduionoGamepad.Core.Logic.Pve;
using ArduionoGamepad.Core.Logic.Pvp;
using ArduionoGamepad.Core.Host;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Настоящие кнопки окна и файлы профилей в тестовой папке. Игровой клиент не требуется.</summary>
public sealed class FarmScreenTests
{
    // Проверяем и выделенное имя, и сообщение о записи. Одного изменения поля ввода недостаточно.
    private static void Save(Dashboard screen, string name)
    {
        screen.Find<TextBox>("farm.name").Text = name;
        screen.Press("farm.save");
        Assert.Equal(name, screen.Find<ComboBox>("farm.list").SelectedItem);
        Assert.Contains("сохранён", screen.Find<TextBlock>("farm.status").Text);
    }

    /// <summary>Сверяем место и флажки после сохранения, переименования, выгрузки и повторного открытия.</summary>
    [Theory]
    [InlineData(600, 470)]
    [InlineData(640, 885)]
    [InlineData(860, 634)]
    public void GatheringProfileCanBeSavedRenamedTransferredAndLoaded(int width, int height) => Run(home =>
    {
        var root = Open(home, width, height);
        root.Press("mode.Fishing");
        root.Choose("profession.profile", 1);
        root.Press("tab.Settings");
        root.Press("option.2");
        root.Press("farm.open");
        Assert.Contains("Рыбалка", root.Find<TextBlock>("farm.activity").Text);
        Assert.False(root.Find<Button>("farm.export").IsEnabled);
        root.Capture("profiles-empty");
        Save(root, "Озеро");
        root.Press("farm.rename");
        root.Find<TextBox>("farm.newName").Text = "Северное озеро";
        root.Press("farm.confirm");
        root.Capture("profiles");
        Assert.Equal("Северное озеро", root.Find<ComboBox>("farm.list").SelectedItem);
        var page = root.Find<FarmWorkspace>("farm.page");
        string path = Path.Combine(home, "удочка.farm.json");
        page.ExportFile(path);
        Assert.True(File.Exists(path));
        root.Press("farm.close");
        root.Choose("profession.profile", 0);
        root.Press("option.2");
        root.Press("farm.open");
        root.Press("farm.delete");
        root.Press("farm.cancel");
        Assert.Single(root.Find<ComboBox>("farm.list").Items);
        root.Press("farm.delete");
        root.Press("farm.confirm");
        Assert.NotNull(root.Find<TextBlock>("farm.empty"));
        root.Find<FarmWorkspace>("farm.page").ImportFile(path);
        Layout(root);
        Assert.Equal("Северное озеро", root.Find<ComboBox>("farm.list").SelectedItem);
        Assert.Contains("Побережье", root.Find<TextBlock>("farm.preview").Text);
        Assert.Contains("Фонтан", root.Find<TextBlock>("farm.current").Text);
        Assert.Equal(1, new ProfileStore(home).Current().Fishing.Number);
        root.Capture("profiles-compare");
        var next = Open(home, width, height);
        next.Press("mode.Fishing");
        next.Press("farm.open");
        next.Press("farm.load");
        Assert.Contains("Северное озеро", next.Find<TextBlock>("farm.applied").Text);
        next.Press("farm.dismiss");
        Assert.Equal(1, next.Find<ComboBox>("profession.profile").SelectedIndex);
        next.Press("tab.Settings");
        Assert.True(next.Find<CheckBox>("option.2").IsChecked);
        var saved = new ProfileStore(home).Current();
        Assert.True(saved.Fishing.Second);
        Assert.Equal(1, saved.Mining.Number);
        Assert.False(saved.Herbalism.Second);
    });

    /// <summary>Профессии и два способа снятия шкур допускают одинаковое имя в независимых списках.</summary>
    [Fact]
    public void EachProfessionAndEachSkinningMethodHasAnIndependentLibrary() => Run(home =>
    {
        var root = Open(home, 860, 860);
        foreach (var job in ModuleCatalog.Jobs)
        {
            root.Press("mode." + job.Id);
            root.Press("farm.open");
            Assert.NotNull(root.Find<TextBlock>("farm.empty"));
            Save(root, "Основной");
            root.Press("farm.load");
            if (job.Craft == PveMode.Skin)
            {
                root.Choose("skin.method", 1);
                root.Press("farm.open");
                Assert.NotNull(root.Find<TextBlock>("farm.empty"));
                Save(root, "Основной");
                Assert.Contains("кожа", root.Find<TextBlock>("farm.preview").Text);
                root.Press("farm.load");
            }
        }
        root.Press("tab.Pve");
        root.Press("farm.open");
        Assert.NotNull(root.Find<TextBlock>("farm.empty"));
    });

    /// <summary>Все режимы PvE и PvP восстанавливают параметры без автоматического старта и отчётов.</summary>
    [Theory]
    [InlineData(640)]
    [InlineData(860)]
    public void EveryTrialAndMatchCanLoadAProfileWithoutAutoStart(int width) => Run(home =>
    {
        var root = Open(home, width, 885);
        root.Press("tab.Pve");
        foreach (var (mode, caption) in ModuleCatalog.Combat)
        {
            root.ChooseCombat(mode);
            root.Press("farm.open");
            Assert.Contains(caption, root.Find<TextBlock>("farm.activity").Text);
            Assert.NotNull(root.Find<TextBlock>("farm.empty"));
            Save(root, "Один и тот же заголовок");
            if (mode == PveMode.DungeonRoute) root.Capture("profiles-route");
            root.Press("farm.load");
            Assert.Equal(caption, root.Find<ComboBox>("pve.mode").SelectedItem);
            Assert.False(root.Find<Button>("pve.stop").IsEnabled);
        }
        root.Press("tab.Pvp");
        foreach (var (mode, caption) in ModuleCatalog.Matches)
        {
            root.Choose("pvp.mode", (int)mode);
            root.Choose("pvp.role", (int)PvpRole.Healer);
            root.Press("farm.open");
            Assert.Contains(caption, root.Find<TextBlock>("farm.activity").Text);
            Assert.NotNull(root.Find<TextBlock>("farm.empty"));
            Save(root, "Один и тот же заголовок");
            root.Press("farm.close");
            root.Choose("pvp.role", (int)PvpRole.Fighter);
            root.Press("farm.open");
            root.Press("farm.load");
            Assert.Equal((int)PvpRole.Healer, root.Find<ComboBox>("pvp.role").SelectedIndex);
            Assert.False(root.Find<Button>("pvp.stop").IsEnabled);
        }
        Assert.False(Directory.Exists(Path.Combine(home, "Reports")));
    });

    /// <summary>После удаления пути можно загрузить копию. При открытой форме, работе и паузе подмена недоступна.</summary>
    [Fact]
    public void RouteCanBeRestoredAfterDeletionButCannotBeSwappedDuringATrialOrDraft() => Run(home =>
    {
        var root = Open(home, 640, 885);
        root.Press("mode.ClothRoute");
        root.Press("farm.open");
        Save(root, "Ткань");
        root.Press("farm.close");
        root.Press("route.delete");
        root.Press("route.confirm");
        root.Press("farm.open");
        Assert.Contains("маршрут", root.Find<TextBlock>("farm.unavailable").Text);
        root.Press("farm.load");
        Assert.Equal("Лагерь разбойников", root.Find<ComboBox>("route.choice").SelectedItem);
        // Профессии открывают редактор из локальной вкладки «Настройки».
        root.Press("tab.Settings");
        Assert.False(root.Find<Button>("farm.open").IsEnabled);
        root.Press("pve.cancel");
        root.Press("pve.run");
        Assert.False(root.Find<Button>("farm.open").IsEnabled);
        root.Press("pve.run");
        Assert.False(root.Find<Button>("farm.open").IsEnabled);
        root.Press("pve.stop");
        Assert.True(root.Find<Button>("farm.open").IsEnabled);
    });

    /// <summary>Ошибки имени, несовместимого вида и повреждения каталога видны в текущей странице.</summary>
    [Fact]
    public void DuplicateNameWrongActivityAndBrokenFilesAreExplainedInline() => Run(home =>
    {
        var root = Open(home);
        root.Press("farm.open");
        Save(root, "Лёд");
        root.Find<TextBox>("farm.name").Text = "ЛЁД";
        root.Press("farm.save");
        Assert.Contains("занято", root.Find<TextBlock>("farm.status").Text);
        Assert.Equal("ЛЁД", root.Find<TextBox>("farm.name").Text);
        var file = Path.Combine(home, "место.farm.json");
        var catalog = Path.Combine(home, "farm-profiles.json");
        root.Find<FarmWorkspace>("farm.page").ExportFile(file);
        root.Press("tab.Professions");
        root.Press("mode.Herbalism");
        root.Press("farm.open");
        root.Find<FarmWorkspace>("farm.page").ImportFile(file);
        Layout(root);
        Assert.Contains("другому занятию", root.Find<TextBlock>("farm.status").Text);
        Assert.NotNull(root.Find<TextBlock>("farm.empty"));
        root.Press("farm.close");
        File.WriteAllText(catalog, "{?");
        root.Press("farm.open");
        Assert.Contains("формат", root.Find<TextBlock>("farm.status").Text);
        Assert.Equal("{?", File.ReadAllText(catalog));
        File.Delete(catalog);
        root.Press("farm.retry");
        Save(root, "Трава");
    });

    /// <summary>Проверяем выбор, подтверждение замены и сохранение текста черновика при изменении ширины.</summary>
    [Fact]
    public void SelectionAndReplaceAreExplicitAndResizeKeepsDraft() => Run(home =>
    {
        var root = Open(home);
        root.Press("farm.open");
        Save(root, "А");
        root.Press("farm.close");
        root.Choose("profession.profile", 1);
        root.Press("farm.open");
        Save(root, "Б");
        root.Press("farm.close");
        root.Press("farm.open");
        Assert.Equal("Б", root.Find<ComboBox>("farm.list").SelectedItem);
        root.Choose("farm.list", 0);
        root.Press("farm.rename");
        root.Find<TextBox>("farm.newName").Text = "Черновик";
        Layout(root, 600, 470);
        Assert.Equal("Черновик", root.Find<TextBox>("farm.newName").Text);
        root.Press("farm.cancel");
        root.Press("farm.update");
        Assert.Contains("Саронит", root.Find<TextBlock>("farm.preview").Text);
        root.Press("farm.confirm");
        Assert.Contains("Титан", root.Find<TextBlock>("farm.preview").Text);
        Assert.Equal("А", root.Find<ComboBox>("farm.list").SelectedItem);
        Assert.Equal(2, root.Find<ComboBox>("farm.list").Items.Count);
    });
}
