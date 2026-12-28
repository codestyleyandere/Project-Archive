namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Действия редактора, изменяющие приоритет и структуру ротации.</summary>
public class EditorTests
{
    /// <summary>Проверяем результат переноса строк и отключения правила после смены профиля.</summary>
    [Theory]
    [InlineData(860, 796)]
    [InlineData(640, 885)]
    public void ReorderingDisablingAndSwitchingProfilesRetainsChanges(int width, int height) => Run(home =>
    {
        var screen = Open(home, width, height);
        screen.Press("tab.Rotations");
        screen.Capture("rotations");
        Assert.False(screen.Find<Button>("up.0").IsEnabled);
        Assert.False(screen.Find<Button>("down.2").IsEnabled);
        screen.Press("up.1");
        screen.Press("enabled.1");
        screen.Press("down.1");
        screen.Press("tab.Professions");
        screen.Press("mode.Herbalism");
        screen.Press("mode.Fishing");
        screen.Press("tab.Rotations");
        Assert.False(screen.Find<CheckBox>("enabled.2").IsChecked);
        var saved = new RotationStore(home).Load("Кто").Profile.Active!;
        Assert.Equal(["Прерывание", "Обычная атака", "Защита"], saved.Rules.Select(rule => rule.Ability));
        Assert.False(saved.Rules[2].Enabled);
        var reopened = Open(home, width, height);
        reopened.Press("tab.Rotations");
        Assert.False(reopened.Find<CheckBox>("enabled.2").IsChecked);
        reopened.Capture("priority");
        Assert.Contains(All<TextBlock>(reopened.Find<Border>("priority.0")), text => text.Text == "Прерывание");
    });

    /// <summary>Вложенные группы, отрицания и названия эффектов переживают чтение формы.</summary>
    [Theory]
    [InlineData(762)]
    [InlineData(584)]
    public void RuleDraftKeepsNestedGroupsAndNamedEffects(int width) => Run(_ =>
    {
        var original = new Rule("Заслон", "Ctrl+1", Aim.Ally, Group.All(
            new Test(Metric.AllyHealth, Compare.AtMost, 60),
            new Group(Join.Any, [
                new Test(Metric.Primary, Compare.AtLeast, 20),
                new Test(Metric.DebuffSeconds, Compare.Less, 4.5m, "Уязвимость", Unit.Ally, true)
            ], true)));
        var editor = new RuleEditor(original);
        var form = Form(editor, width, 540);
        form.Capture("rule");
        Assert.Equal(original.When.Describe(), editor.Read().When.Describe());
        form.Find<TextBox>("rule.ability").Text = "Свет";
        form.Find<TextBox>("rule.key").Text = "Alt+G";
        form.Choose("rule.aim", (int)Aim.Current);
        form.Press("rule.enabled");
        form.Press("group.remove");
        form.Press("group.test");
        var second = All<ConditionEditor>(form).Last();
        second.Choose("test.metric", (int)Metric.Buff);
        second.Choose("test.unit", (int)Unit.Target);
        second.Find<TextBox>("test.name").Text = "Крылья";
        second.Choose("test.metric", (int)Metric.BuffSeconds);
        second.Find<TextBox>("test.value").Text = "3,7";
        var updated = editor.Read();
        Assert.False(updated.Enabled);
        Assert.Equal(Aim.Current, updated.Aim);
        Assert.Equal("Alt+G", updated.Key);
        Assert.Equal("Свет", updated.Ability);
        Assert.Equal(2, updated.When.Children.Length);
        Assert.Equal(new Test(Metric.BuffSeconds, Compare.AtLeast, 3.7m, "Крылья", Unit.Target),
            updated.When.Children[1]);
        Assert.Equal("Заслон", original.Ability);
        Assert.Equal(3, original.When.Leaves().Count());
    });

    /// <summary>Все виды показателей и правило без условий создаются через поля редактора.</summary>
    [Fact]
    public void EmptyUnconditionalRuleAndEveryMetricWorkWithoutTypingCode() => Run(_ =>
    {
        var editor = new RuleEditor(null);
        var form = Form(editor, 746, 600);
        Assert.Throws<InvalidDataException>(() => editor.Read());
        form.Find<TextBox>("rule.ability").Text = "Своя способность";
        form.Find<TextBox>("rule.key").Text = "Е";
        Assert.Empty(editor.Read().When.Children);
        form.Press("group.test");
        foreach (var metric in Enum.GetValues<Metric>())
        {
            form.Choose("test.metric", (int)metric);
            if (metric.NeedsName())
                form.Find<TextBox>("test.name").Text = "Щит";
            Assert.Equal(metric, Assert.Single(editor.Read().When.Leaves()).Metric);
        }
        form.Press("test.remove");
        form.Press("group.add");
        Assert.Single(editor.Read().When.Leaves());
        form.Press("test.remove");
        Assert.Throws<InvalidDataException>(() => editor.Read());
        form.Press("group.remove");
        Assert.Empty(editor.Read().When.Children);
    });

    /// <summary>Учебный урон требует явного выбора и сохраняется при обмене файлом.</summary>
    [Theory]
    [InlineData(762)]
    [InlineData(584)]
    public void DamageIsAnExplicitLocalSettingAndSurvivesExport(int width) => Run(home =>
    {
        var editor = new RuleEditor(new("Проба", "3", Aim.Enemy, Group.All()));
        var form = Form(editor, width, 500);
        Assert.Null(editor.Read().Training);
        form.Choose("rule.effect", (int)TrainingKind.Damage);
        form.Find<TextBox>("rule.damage").Text = "101";
        Assert.Throws<InvalidDataException>(() => editor.Read());
        form.Find<TextBox>("rule.damage").Text = "25";
        Layout(form);
        form.Capture("rule-damage");
        var rule = editor.Read();
        var store = new RotationStore(home);
        var path = Path.Combine(store.PrepareExchangeDirectory(), "test.json");
        store.Export(path, new("Тест", [rule]));
        var imported = RotationStore.Import(path).Rules.Single();
        Assert.Equal(new TrainingEffect(TrainingKind.Damage, 25), imported.Training);
        form.Choose("rule.effect", (int)TrainingKind.Guard);
        Assert.Throws<InvalidDataException>(() => editor.Read());
        form.Choose("rule.aim", (int)Aim.Self);
        Assert.Equal(TrainingKind.Guard, editor.Read().Training!.Kind);
        form.Choose("rule.effect", (int)TrainingKind.Advice);
        Assert.Null(editor.Read().Training);
    });

    // Подготавливаем форму с реальной компоновкой для обращения к вложенным контролам.
    private static Border Form(FrameworkElement editor, int width, int height)
    {
        var border = Ui.Frame(editor, Ui.CanvasColor, radius: 0);
        border.Resources = new ResourceDictionary
        {
            Source = new Uri("/ArduionoGamepad;component/Theme.xaml", UriKind.Relative)
        };
        TextBlock.SetFontFamily(border, new FontFamily("Segoe UI"));
        TextBlock.SetFontSize(border, 14);
        border.UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(border, TextFormattingMode.Display);
        Layout(border, width, height);
        return border;
    }
}
