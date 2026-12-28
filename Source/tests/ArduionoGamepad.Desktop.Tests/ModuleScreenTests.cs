namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Видимость разделов, сохранение выбора и защита открытой формы или сеанса.</summary>
public sealed class ModuleScreenTests
{
    // Проверяем фактическое отсутствие кнопки в дереве, а не только её недоступность.
    private static void Missing(Dashboard screen, string id) =>
        Assert.DoesNotContain(All<Button>(screen), b => AutomationProperties.GetAutomationId(b) == id);

    /// <summary>Симулятор сначала скрыт, связанные ссылки следуют за доступностью разделов.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void SimulatorIsOptInAndDoesNotLeaveBrokenShortcuts(int width, int height) => Run(home =>
    {
        var root = Open(home, width, height);
        Missing(root, "tab.Simulator");
        root.Press("tab.Rotations");
        Missing(root, "rotation.check");
        root.Press("tab.Style");
        Missing(root, "guide.Simulator");
        root.Press("guide.Modules");
        Assert.False(root.Find<CheckBox>("module.Simulator").IsChecked);
        Assert.False(File.Exists(Path.Combine(home, "modules.json")));
        root.Capture("modules");
        root.Press("module.Simulator");
        root.Press("module.Rotations");
        root.Press("tab.Simulator");
        Missing(root, "sample.edit");
        Assert.True(root.Find<Button>("sample.compare").IsEnabled);
        var next = Open(home, width, height);
        Missing(next, "tab.Rotations");
        next.Press("tab.Pve");
        Missing(next, "pve.editor");
        next.Press("tab.Pvp");
        Missing(next, "pvp.editor");
        next.Press("tab.Simulator");
        next.Press("sample.modules");
        next.Press("modules.reset");
        Missing(next, "tab.Simulator");
        next.Press("tab.Rotations");
        Missing(next, "rotation.check");
    });

    /// <summary>Пустое меню восстанавливается из постоянных настроек в заголовке.</summary>
    [Fact]
    public void DisablingEverySectionKeepsTheSettingsButtonAndReset() => Run(home =>
    {
        var root = Open(home, 600, 470);
        root.Press("tab.Modules");
        foreach (var page in ModuleCatalog.Pages)
        {
            string id = "module." + page.Key;
            if (root.Find<CheckBox>(id).IsChecked == true) root.Press(id);
        }
        var next = Open(home, 600, 470);
        Assert.Empty(All<Button>(next.Find<ScrollViewer>("tabs")));
        Assert.True(next.Find<Button>("tab.Modules").IsEnabled);
        Assert.Equal("Настройки программы", next.Find<TextBlock>("page.state").Text);
        next.Capture("modules-empty");
        next.Press("modules.reset");
        next.Press("tab.Professions");
        Assert.True(next.Find<Button>("mode.Mining").IsEnabled);
        Missing(next, "tab.Simulator");
    });

    /// <summary>Автоматический выбор видимого режима не должен стирать исходный вариант из профиля.</summary>
    [Fact]
    public void OnlyVisibleJobsAndModesAreChosenWithoutOverwritingStoredSelections() => Run(home =>
    {
        var root = Open(home, 860, 860);
        root.Press("tab.Pve");
        root.ChooseCombat(Core.Logic.Pve.PveMode.MobRoute);
        var before = File.ReadAllText(Path.Combine(home, "pve.json"));
        root.Press("tab.Modules");
        root.Press("module.PvE.MobRoute");
        root.Press("module.PvP.Coach");
        root.Press("module.Job.Mining");
        root.Press("module.Job.ClothRoute");
        root.Press("tab.Professions");
        Missing(root, "mode.ClothRoute");
        Missing(root, "mode.Mining");
        Assert.Equal("Выбрано", AutomationProperties.GetItemStatus(root.Find<Button>("mode.Herbalism")));
        root.Press("tab.Pvp");
        Assert.Equal("Серия полей боя", root.Find<ComboBox>("pvp.mode").SelectedItem);
        root.Choose("pvp.mode", 1);
        Assert.Equal("Арена", root.Find<ComboBox>("pvp.mode").SelectedItem);
        root.Press("tab.Pve");
        Assert.Equal("Фарм выбранных мобов", root.Find<ComboBox>("pve.mode").SelectedItem);
        Assert.Equal(before, File.ReadAllText(Path.Combine(home, "pve.json")));
        root.Press("tab.Modules");
        root.Press("module.PvE.MobRoute");
        root.Press("tab.Pve");
        Assert.Equal("Фарм мобов по маршруту", root.Find<ComboBox>("pve.mode").SelectedItem);
    });

    /// <summary>Активный сеанс и открытый черновик нельзя лишить пути возврата.</summary>
    [Fact]
    public void ActiveSessionAndUnsavedEditorCannotBeHiddenUntilClosed() => Run(home =>
    {
        var root = Open(home);
        root.Press("mode.ClothRoute");
        root.Press("tab.Settings");
        root.Find<TextBox>("route.name").Text = "Мой черновик";
        root.Press("tab.Modules");
        Assert.False(root.Find<CheckBox>("module.Job.ClothRoute").IsEnabled);
        Assert.False(root.Find<CheckBox>("module.Professions").IsEnabled);
        root.Press("tab.Professions");
        Assert.Equal("Мой черновик", root.Find<TextBox>("route.name").Text);
        root.Press("pve.cancel");
        root.Press("pve.run");
        root.Press("tab.Modules");
        Assert.False(root.Find<CheckBox>("module.Job.ClothRoute").IsEnabled);
        root.Press("pve.stop");
        Assert.True(root.Find<CheckBox>("module.Job.ClothRoute").IsEnabled);
        root.Press("module.Job.ClothRoute");
        root.Press("tab.Professions");
        Missing(root, "mode.ClothRoute");
        root.Press("tab.Pvp");
        root.Press("pvp.run");
        root.Press("tab.Modules");
        Assert.False(root.Find<CheckBox>("module.Pvp").IsEnabled);
        root.Press("pvp.stop");
        Assert.True(root.Find<CheckBox>("module.Pvp").IsEnabled);
    });

    /// <summary>Повреждение или внешнее изменение файла блокирует замену до повторного чтения.</summary>
    [Fact]
    public void BrokenOrExternallyChangedSettingsAreNeverReplaced() => Run(home =>
    {
        Directory.CreateDirectory(home);
        string file = Path.Combine(home, "modules.json");
        File.WriteAllText(file, "{?");
        var root = Open(home);
        Assert.False(root.Find<Button>("modules.reset").IsEnabled);
        Assert.Equal("{?", File.ReadAllText(file));
        File.Delete(file);
        root.Press("modules.reload");
        root.Press("module.Client");
        File.WriteAllText(file, "новый файл");
        root.Press("module.Pve");
        Assert.Equal("новый файл", File.ReadAllText(file));
        Assert.False(root.Find<CheckBox>("module.Pve").IsEnabled);
        Assert.True(root.Find<Button>("tab.Pve").IsEnabled);
        root.Press("tab.Pvp");
        root.Press("pvp.run");
        root.Press("tab.Modules");
        Assert.False(root.Find<Button>("modules.reload").IsEnabled);
        root.Press("pvp.stop");
        Assert.True(root.Find<Button>("modules.reload").IsEnabled);
    });
}
