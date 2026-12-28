namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Работа ручной формы и предупреждений на разных специализациях.</summary>
public class SimulationTests
{
    /// <summary>Повторяем пример из списка идей только через действия пользователя.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void IdeasExampleCanBeReproducedFromTheScreen(int width, int height) => Run(home =>
    {
        var screen = OpenWithSimulator(home, width, height);
        screen.Press("tab.Rotations");
        screen.Press("rotation.check");
        string Answer() => screen.Find<TextBlock>("sample.next").Text;
        Assert.Equal("Защита", Answer());
        Assert.Contains("30%", screen.Find<TextBlock>("detail.1").Text);
        Assert.Contains("выше", screen.Find<TextBlock>("reason.2").Text);
        Assert.Contains("выше", screen.Find<TextBlock>("reason.3").Text);
        screen.Capture("simulator");
        screen.Press("available.Защита");
        Assert.Equal("Прерывание", Answer());
        Assert.Contains("недоступна", screen.Find<TextBlock>("reason.1").Text);
        screen.Press("sample.interruptible");
        Assert.Equal("Обычная атака", Answer());
        screen.Press("available.Обычная атака");
        Assert.Equal("Ждать", Answer());
        screen.Press("sample.check");
        if (width == 640)
        {
            var viewport = screen.Find<ScrollViewer>("body");
            var panel = screen.Find<Border>("sample.breakdown");
            Assert.Contains("Ждать", AutomationProperties.GetName(panel));
            var first = screen.Find<TextBlock>("reason.1");
            var last = screen.Find<TextBlock>("reason.3");
            Assert.True(first.TranslatePoint(new Point(0, 0), viewport).Y >= 0);
            Assert.True(last.TranslatePoint(new Point(0, last.ActualHeight), viewport).Y <= viewport.ViewportHeight);
        }
        screen.Capture("waiting");
        screen.Press("sample.reset");
        Assert.Equal("Защита", Answer());
        screen.Find<TextBox>("sample.PlayerHealth").Text = "101";
        Layout(screen);
        Assert.Contains("100", screen.Find<TextBlock>("sample.error").Text);
        Assert.DoesNotContain(All<TextBlock>(screen), t => AutomationProperties.GetAutomationId(t) == "sample.next");
        screen.Find<TextBox>("sample.PlayerHealth").Text = "60";
        Layout(screen);
        Assert.Equal("Прерывание", Answer());
        screen.Choose("sample.target", (int)TargetKind.None);
        Assert.False(screen.Find<TextBox>("sample.Distance").IsEnabled);
        Assert.Equal("Ждать", Answer());
        screen.Press("sample.edit");
        screen.Press("tab.Simulator");
        Assert.Equal("60", screen.Find<TextBox>("sample.PlayerHealth").Text);
        screen.Press("sample.reset");
        screen.Press("sample.edit");
        screen.Press("up.1");
        screen.Press("rotation.check");
        Assert.Equal("Прерывание", Answer());
        Assert.Equal("30", screen.Find<TextBox>("sample.PlayerHealth").Text);
        screen.Find<ScrollViewer>("body").ScrollToBottom();
        Layout(screen);
        screen.Capture("simulator-bottom");
    });

    /// <summary>Форма даёт задать эффекты по имени и доступность способности, отсутствующей в строках ротации.</summary>
    [Fact]
    public void NamedEffectsAndExternalAbilityReferencesAreEditableThroughTheForm() => Run(home =>
    {
        var conditions = Group.All(new Test(Metric.BuffStacks, Compare.AtLeast, 2, "Решимость"),
            new Test(Metric.BuffSeconds, Compare.Greater, 2, "Решимость"),
            new Test(Metric.Debuff, Compare.Equal, 1, "Метка", Unit.Target),
            new Test(Metric.Ready, Compare.Equal, 0, "Удар"),
            new Test(Metric.Attacked, Compare.Equal, 1));
        var rotation = new Rotation("С эффектами", [new("Щит", "F", Aim.Self, conditions)]);
        var screen = Custom(home, rotation);
        screen.Press("tab.Simulator");
        Assert.False(screen.Find<TextBox>("effect.0.stacks").IsEnabled);
        screen.Press("effect.0.present");
        screen.Press("effect.1.present");
        screen.Press("sample.attacked");
        screen.Press("available.Удар");
        Assert.Equal("Ждать", screen.Find<TextBlock>("sample.next").Text);
        screen.Find<TextBox>("effect.0.stacks").Text = "2";
        screen.Find<TextBox>("effect.0.seconds").Text = "2,1";
        Layout(screen);
        Assert.Equal("Щит", screen.Find<TextBlock>("sample.next").Text);
        Assert.Contains("2,1", screen.Find<TextBlock>("detail.1").Text);
        Assert.Contains("\n", screen.Find<TextBlock>("detail.1").Text);
        screen.Find<ScrollViewer>("body").ScrollToBottom();
        Layout(screen);
        screen.Capture("effects");
        screen.Find<TextBox>("effect.0.seconds").Text = "2";
        Layout(screen);
        Assert.Equal("Ждать", screen.Find<TextBlock>("sample.next").Text);
        screen.Choose("sample.target", (int)TargetKind.None);
        Assert.False(screen.Find<CheckBox>("effect.1.present").IsEnabled);
    });

    /// <summary>Замечания в редакторе и симуляторе пересчитываются после выключения правила.</summary>
    [Fact]
    public void WarningsAppearInEditorAndSimulationAndAreRecomputedOnDisable() => Run(home =>
    {
        var rule = new Rule("Пример", "1", Aim.Self, Group.All());
        var screen = Custom(home, new("Ошибки", [rule, rule, rule with { Ability = "Запасная" },
            rule with { When = Group.All(new Test(Metric.Enemies, Compare.Less, 0)) }]));
        screen.Press("tab.Rotations");
        Assert.Contains("Недостижимо", screen.Find<TextBlock>("warning.2").Text);
        Assert.Contains("Резервное", screen.Find<TextBlock>("warning.3").Text);
        Assert.Contains("Противоречие", screen.Find<TextBlock>("warning.4").Text);
        screen.Press("warnings.go");
        var body = screen.Find<ScrollViewer>("body");
        var warning = screen.Find<TextBlock>("warning.2");
        Assert.InRange(warning.TranslatePoint(new Point(0, 0), body).Y, 0, body.ViewportHeight - warning.ActualHeight);
        // В высоком окне блок уже виден. В низком проверяем, что кнопка действительно прокручивает страницу.
        Layout(screen, 860, 470);
        body.ScrollToTop();
        Layout(screen);
        Assert.True(body.ScrollableHeight > 0);
        screen.Press("warnings.go");
        Assert.True(body.VerticalOffset > 0);
        Layout(screen, 860, 860);
        body.ScrollToBottom();
        Layout(screen);
        screen.Capture("warnings");
        screen.Press("enabled.0");
        screen.Press("rotation.check");
        Assert.DoesNotContain(All<TextBlock>(screen), t => AutomationProperties.GetAutomationId(t) == "warning.2");
        Assert.Contains("выключено", screen.Find<TextBlock>("reason.1").Text);
        Assert.Contains("Противоречие", screen.Find<TextBlock>("warning.4").Text);
    });

    /// <summary>Пустая специализация имеет доступный выход, ручные состояния разных специализаций не смешиваются.</summary>
    [Fact]
    public void EmptyProfileIsActionableAndInputsAreSeparateForEachSpecialization() => Run(home =>
    {
        var store = new RotationStore(home);
        var lib = store.Load("Альдор").Open("Альдор", "Свет");
        lib = lib.Update(lib.Profile.Add(Rotation.Example)).Open("Альдор", "Защита");
        store.Save(lib);
        var screen = OpenWithSimulator(home, 860, 860);
        screen.Press("tab.Simulator");
        screen.Press("sample.edit");
        screen.Choose("rotation.profile", 0);
        screen.Press("tab.Simulator");
        screen.Find<TextBox>("sample.PlayerHealth").Text = "11";
        Layout(screen);
        screen.Press("sample.edit");
        screen.Choose("rotation.profile", 1);
        screen.Press("tab.Simulator");
        Assert.Equal("30", screen.Find<TextBox>("sample.PlayerHealth").Text);
        screen.Press("sample.edit");
        screen.Choose("rotation.profile", 0);
        screen.Press("tab.Simulator");
        Assert.Equal("11", screen.Find<TextBox>("sample.PlayerHealth").Text);
    });

    // Собираем локальный набор правил для проверки конкретных полей ввода.
    private static Dashboard Custom(string home, Rotation rotation)
    {
        var store = new RotationStore(home);
        var library = store.Load("Альдор");
        store.Save(library.Update(library.Profile.Update(rotation)));
        return OpenWithSimulator(home, 860, 860);
    }
}
