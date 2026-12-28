using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Предпросмотр запуска должен быть безопасен для ранее сохранённых настроек.</summary>
public sealed class ReadinessTests
{
    /// <summary>Сохраняем старую защитную ротацию и добавляем новый пример только по запросу.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void OldShieldProfileStaysIntactAndANewExampleIsAddedOnlyOnRequest(int width, int height) => Run(home =>
    {
        var store = new RotationStore(home);
        var library = store.Load("Альдор");
        var old = new Rotation("Старый щит", [new("Щит", "1", Aim.Self, Group.All())]);
        store.Save(library.Update(library.Profile.Update(old)));
        var screen = Open(home, width, height);
        screen.Press("tab.Pve");
        Assert.Contains("уроном", screen.Find<TextBlock>("pve.missing").Text);
        screen.Press("pve.run");
        screen.Press("pve.fast");
        Assert.Contains("победы нет", screen.Find<TextBlock>("pve.current").Text);
        Assert.Equal("0 / 0", screen.Find<TextBlock>("pve.kills").Text);
        Assert.Equal("0 / 0", screen.Find<TextBlock>("pve.skins").Text);
        Assert.Equal("0 / 0 с", screen.Find<TextBlock>("pve.combat").Text);
        var outcome = screen.Find<TextBlock>("pve.current");
        var bottom = outcome.TranslatePoint(new System.Windows.Point(0, outcome.ActualHeight), screen);
        Assert.InRange(bottom.Y, 0, height - 40);
        screen.Capture("pve-shield");
        screen.Press("tab.Rotations");
        screen.Press("rotation.example");
        var after = store.Load("Другой").Profile;
        Assert.Equal(2, after.Rotations.Length);
        Assert.Equal("Старый щит", after.Rotations[0].Name);
        Assert.Null(after.Rotations[0].Rules[0].Training);
        Assert.Equal(100, after.Active!.Rules[2].Training!.Damage);
        screen.Press("tab.Pve");
        screen.Choose("pve.rotation", 1);
        screen.Press("pve.run");
        screen.Press("pve.fast");
        Assert.Equal("3/3", screen.Find<TextBlock>("pve.progress").Text);
    });

    /// <summary>Проверка не пишет настройки или отчёт и ведёт к конкретному полю исправления.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void PreviewCannotWriteSettingsOrCreateAReportAndCanOpenTheExactCorrection(int width, int height) => Run(home =>
    {
        var root = Open(home, width, height);
        root.Press("tab.Pve");
        Assert.Equal("Готово к демонстрации", root.Find<TextBlock>("pve.check.status").Text);
        var file = new PveStore(home).FilePath;
        Assert.False(File.Exists(file));
        root.Press("pve.edit");
        root.Find<TextBox>("pve.field.exclude").Text = "волк";
        root.Press("pve.save");
        string before = File.ReadAllText(file);
        Assert.Equal("Конфликт настроек", root.Find<TextBlock>("pve.check.status").Text);
        Assert.False(root.Find<Button>("pve.run").IsEnabled);
        root.Capture("pve-check-exclusions");
        root.Press("pve.fix.Exclusions");
        Assert.Equal("волк", root.Find<TextBox>("pve.field.exclude").Text);
        root.Find<TextBox>("pve.field.exclude").Text = "";
        root.Press("pve.cancel");
        Assert.False(root.Find<Button>("pve.run").IsEnabled);
        Assert.Equal(before, File.ReadAllText(file));
        root.ChooseCombat(PveMode.Quest);
        root.Press("pve.edit");
        root.Find<TextBox>("pve.field.level").Text = "80";
        root.Press("pve.save");
        Assert.Equal("Не хватает данных", root.Find<TextBlock>("pve.check.status").Text);
        Assert.Contains("максимум 40", root.Find<TextBlock>("pve.check.Level").Text);
        Assert.True(root.Find<Button>("pve.run").IsEnabled);
        root.Capture("pve-check-level");
        root.Press("pve.fix.Level");
        Assert.Equal("80", root.Find<TextBox>("pve.field.level").Text);
        root.Press("pve.cancel");
        root.ChooseCombat(PveMode.Dungeon);
        root.Press("pve.edit");
        root.Choose("pve.field.role", (int)DungeonRole.Healer);
        root.Press("pve.save");
        Assert.False(root.Find<Button>("pve.run").IsEnabled);
        root.Capture("pve-check-role");
        root.Press("pve.fix.Queue");
        Assert.Equal("Подземелья · только очередь", root.Find<ComboBox>("pve.mode").SelectedItem);
        Assert.Contains("Лекарь", root.Find<TextBlock>("pve.check.scope").Text);
        Assert.True(root.Find<Button>("pve.run").IsEnabled);
        Assert.False(Directory.Exists(Path.Combine(home, "Reports")));
    });
}
