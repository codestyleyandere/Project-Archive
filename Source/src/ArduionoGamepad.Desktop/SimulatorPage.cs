namespace ArduionoGamepad.Desktop;

// Связывает ручные параметры и разбор правил. Изменения формы пересчитывают только предварительный просмотр.

internal sealed partial class Dashboard
{
    private readonly IRotationPreview _preview = new RotationPreview();
    private readonly Dictionary<(string Character, string Spec), CombatSample> _samples = [];

    private ComparisonWorkspace? _comparison;

    // Передаём в сравнение проверенное состояние и определяем, какой шаг вернётся в редактор.
    private void CompareSamples(CombatSample sample)
    {
        var store = new ComparisonStore(Path.GetDirectoryName(_pveStore.FilePath)!);
        _comparison = new ComparisonWorkspace(Profile, sample, _preview, store, selected =>
        {
            _samples[(Profile.Character, Profile.Spec)] = selected;
            _comparison = null;
            DrawBody();
            _body.ScrollToTop();
        });
        DrawBody();
        _body.ScrollToTop();
    }

    // Открываем ручной пример, страницу сравнения или объяснение, почему пока нечего проверять.
    private FrameworkElement Simulator()
    {
        if (_comparison != null)
            return _comparison;
        var edit = Available(Section.Rotations)
            ? Btn("В редактор", () => Navigate(Section.Rotations), Icon.Back, small: true).Id("sample.edit")
            : Btn("Разделы", () => Navigate(Section.Modules), Icon.Settings, small: true).Id("sample.modules");
        if (Active is not { } rotation)
        {
            var empty = Txt("В этом профиле нет ротаций. Создайте свою или импортируйте файл.", Muted, wrap: true);
            return PanelBox(Icon.Trial, "Симулятор", empty.Space(14, 16, 14, 16), edit);
        }

        var sampleKey = (Profile.Character, Profile.Spec);
        var compare = Btn("Сравнить", () => CompareSamples(_samples[sampleKey]), Icon.Copy, "Flat", Blue, true)
            .Id("sample.compare", "Сравнить две ротации на ручных состояниях");
        var form = new SimulationForm(rotation, _samples.GetValueOrDefault(sampleKey) ?? new CombatSample(), compare);
        var summary = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var details = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        void Refresh(bool explicitCheck)
        {
            try
            {
                var state = form.Read(explicitCheck);
                Preview result = _preview.Evaluate(rotation, state);
                _samples[sampleKey] = state;
                compare.IsEnabled = true;
                summary.Content = Summary(result);
                details.Content = Explain(result, _narrow);
                if (explicitCheck)
                {
                    if (_narrow)
                        ScrollToPanel(details);
                    else
                        _body.ScrollToTop();
                }
            }
            catch (Exception ex) when (IsUserError(ex))
            {
                compare.IsEnabled = false;
                summary.Content = Frame(Stack(Txt("Проверьте значение", Red, 14, true),
                    Txt(ex.Message, Red, 13, wrap: true).Id("sample.error").Space(top: 5)),
                    "#FFF4F1", "#E8B6AE", padding: new Thickness(14, 11, 14, 11));
                details.Content = null;
            }
        }

        form.Changed += () => Refresh(false);
        var pick = Choice(Profile.Rotations.Select(r => r.Name), Profile.Selected, index =>
            Protect(() => SaveProfile(Profile with { Selected = index }, "Ротация выбрана"))).Id("sample.rotation", "Ротация");
        var reset = Btn("Сбросить", () =>
        {
            _samples.Remove(sampleKey);
            DrawBody();
            _body.ScrollToTop();
        }, Icon.Reset, small: true).Id("sample.reset");
        var check = Btn("Проверить", () => Refresh(true), Icon.Trial, "Primary", small: true).Id("sample.check");
        var header = Row((0, edit.Space(right: 10)), (-1, pick), (0, reset.Space(left: 10)), (0, check.Space(left: 8)));
        var warnings = Diagnostics(rotation, out int count);
        var trace = Stack(details);
        if (warnings != null)
        {
            trace.Children.Insert(0, WarningLink(warnings, count).Space(bottom: 7));
            trace.Children.Add(warnings.Space(top: 12));
        }
        FrameworkElement body = _narrow ? Stack(summary, form.Space(top: 14), trace.Space(top: 14))
            : Row((-1, form), (14, new Border()), (-1, Stack(summary, trace.Space(top: 14))));
        Refresh(false);
        return Stack(header, body.Space(top: 14));
    }

    // Сводка содержит первую выбранную способность либо причину ожидания.
    private static Border Summary(Preview result)
    {
        var choice = result.Selected;
        string color = choice == null ? Amber : "#114F98";
        var caption = Row((0, Glyph(Icon.Trial, color).Space(right: 7)), (-1, Txt("Следующая способность", color, 13, true)),
            (0, Txt("Демо", Muted, 13)));
        var label = Txt(result.Next, color, 18, true, true).Id("sample.next");
        var note = Txt(result.Summary, Ink, 13, wrap: true).Id("sample.summary");
        return Frame(Stack(caption, label.Space(top: 5), note.Space(top: 3)),
            choice == null ? "#FFF8EA" : Chosen, choice == null ? "#E8CF9C" : "#ACCBEF",
            padding: new Thickness(14, 12, 14, 12));
    }

    // Результат сохраняет объяснения всех строк, даже тех, что стоят ниже выбранной.
    private static FrameworkElement Explain(Preview result, bool narrow)
    {
        var rows = Stack().Space(14, right: 14);
        foreach (var item in result.Decisions)
        {
            if (item.Priority > 1)
                rows.Children.Add(Divider());
            bool chosen = item.Verdict == Verdict.Chosen;
            string label = item.Verdict switch
            {
                Verdict.Chosen => "Выбрано",
                Verdict.Disabled => "Выключено",
                Verdict.LowerPriority => "Ниже по списку",
                _ => "Пропуск"
            };
            var name = Txt($"{item.Priority}. {item.Rule.Ability}", Ink, 14, true, true);
            var verdict = Txt(label, chosen ? Green : Muted, 13, true);
            var reason = Txt(item.Reason, chosen ? Green : Ink, 13, wrap: true).Id($"reason.{item.Priority}");
            var detail = Txt(item.Detail, Muted, 13, wrap: true).Id($"detail.{item.Priority}");
            rows.Children.Add(Stack(Row((-1, name), (0, verdict.Space(left: 8))),
                reason.Space(top: 3), detail.Space(top: 3)).Space(0, 10, 0, 10));
        }
        if (result.Decisions.IsEmpty)
            rows.Children.Add(Txt("Откройте редактор и добавьте способность.", Muted, 13, wrap: true).Space(top: 12, bottom: 12));
        // В узком окне результат расположен над формой и может оказаться выше видимой области.
        string caption = narrow ? "Разбор правил · " + result.Next : "Разбор правил";
        return PanelBox(Icon.Journal, caption, rows).Id("sample.breakdown", caption);
    }

    // Перемещаем область просмотра к нужной карточке без открытия нового окна.
    private void ScrollToPanel(FrameworkElement panel)
    {
        _body.Dispatcher.BeginInvoke(() =>
        {
            if (!_body.IsAncestorOf(panel))
                return;
            var top = panel.TranslatePoint(new Point(0, 0), _body).Y;
            _body.ScrollToVerticalOffset(Math.Max(0, _body.VerticalOffset + top - 10));
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // Переход к подробным замечаниям показывает их количество рядом с результатом.
    private Button WarningLink(Border panel, int count)
    {
        var button = Btn($"Проверка · {count}", () => ScrollToPanel(panel),
            Icon.Warning, "Flat", Amber, true).Id("warnings.go", "Перейти к предупреждениям");
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.ToolTip = "Перейти к предупреждениям о правилах";
        return button;
    }

    // Готовим карточку статической проверки только при наличии замечаний.
    private static Border? Diagnostics(Rotation rotation, out int count)
    {
        var warnings = RotationDiagnostics.Analyze(rotation);
        count = warnings.Length;
        if (warnings.IsEmpty)
            return null;
        var output = Stack();
        output.Children.Add(Inline(Glyph(Icon.Warning, Amber).Space(right: 8),
            Txt("Проверка условий и приоритета", Amber, 14, true)));
        foreach (var warning in warnings)
        {
            string name = rotation.Rules[warning.Priority - 1].Ability;
            var text = Txt($"№{warning.Priority} «{name}» · {warning.Reason}", "#724B16", 13, wrap: true);
            output.Children.Add(text.Id("warning." + warning.Priority).Space(top: 7));
        }
        return Frame(output, "#FFF8EA", "#E8CF9C", padding: new Thickness(14, 11, 14, 11));
    }
}
