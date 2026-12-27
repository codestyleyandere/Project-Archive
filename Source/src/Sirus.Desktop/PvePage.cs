using Sirus.Core.Logic;
using Sirus.Core.Logic.Pve;

namespace Sirus.Desktop;

internal sealed partial class Dashboard
{
    private static readonly string[] ModesPve = ["Фарм выбранных мобов", "Снятие шкур · я веду бой", "Распыление"];
    private SessionState PveState => _trial?.State ?? SessionState.Stopped;

    private FrameworkElement PveTools()
    {
        var modes = Choice(ModesPve, (int)Plan.Mode, index => PveAction(() =>
        {
            SetPlan(Plan with { Mode = (PveMode)index });
            _body.ScrollToTop();
        })).Id("pve.mode", "Режим PvE");
        modes.Height = 37;
        modes.IsEnabled = !PveActive && _pveForm == null && _pveLoadError == null;
        var run = Btn(PveState switch
        {
            SessionState.Running => "Пауза", SessionState.Paused => "Продолжить",
            _ when Plan.Mode == PveMode.Disenchant && Plan.Salvage.Mode == SalvageMode.Batch =>
                $"Распылить · {Bag.Count}",
            _ => "Запуск"
        }, () => PveAction(RunPve), PveState == SessionState.Running ? Icon.Pause : Icon.Play, "Primary")
            .Id("pve.run");
        run.MinWidth = 126;
        run.IsEnabled = PveActive || CanPlay;
        var stop = Btn("Стоп", () => PveAction(() => _trial?.Stop()), Icon.Stop).Id("pve.stop");
        stop.IsEnabled = PveActive;
        stop.MinWidth = 83;
        var actions = Inline(run, stop.Space(left: 10));
        var line = Row((0, Txt("Режим PvE").Space(right: 10)), (-1, modes));
        return _narrow ? Stack(line, Row((-1, actions), (0, StepButtons())).Space(top: 10)).Space(10, 10, 10, 10)
            : Row((-1, line), (0, actions.Space(left: 10))).Space(18, 0, 18, 16);
    }

    private Border PveStatus()
    {
        var (label, color) = PveState switch
        {
            SessionState.Running when _trial!.WaitingForPlayer => ("Жду решения", Amber),
            SessionState.Running => ("Работает", Green),
            SessionState.Paused => ("На паузе", "#B26B09"),
            _ => ("Остановлено", "#788394")
        };
        var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Paint(color) };
        var action = Txt(_trial?.Current ?? "PvE · локальные примеры", Muted, 13).Id("pve.action");
        action.ToolTip = action.Text;
        var bar = Frame(Row((0, dot), (0, Txt(label, Muted, 13, true).Id("pve.state").Space(10, right: 10)),
            (-1, action), (0, Txt("Демонстрационные данные", Muted, 13).Space(left: 10))),
            "#E9EEF5", padding: new Thickness(16, 10, 16, 10));
        bar.CornerRadius = new CornerRadius(0, 0, 9, 9);
        bar.BorderBrush = Paint(LineColor);
        bar.BorderThickness = new Thickness(0, 1, 0, 0);
        return bar;
    }

    private FrameworkElement PvePage()
    {
        if (_pveForm != null)
        {
            _pveForm.Adjust(_narrow, _pveError);
            return _pveForm;
        }
        var page = Stack();
        if ((_pveLoadError ?? _pveError) is { } error)
            page.Children.Add(Txt(error, Red, wrap: true).Id("pve.error").Space(bottom: 10));

        var edit = Btn("Параметры", () => PveAction(() =>
        {
            _pveForm = new PveForm(Plan, save => PveAction(() =>
            {
                if (save) SetPlan(_pveForm!.Read());
                else _pveForm = null;
                _body.ScrollToTop();
            }));
            _body.ScrollToTop();
        }), Icon.Edit, small: true).Id("pve.edit");
        edit.IsEnabled = !PveActive && _pveLoadError == null;
        var people = Choice(_library.Profiles.Select(p => p.Character + " · " + p.Spec), _library.Current,
            index => Protect(() => SaveLibrary(_library with { Current = index }, "Профиль выбран")))
            .Id("pve.profile", "Персонаж и специализация");
        var setup = Stack(PveRow("Профиль", people), PveRow("Пример", ExampleChoice()).Space(top: 8));
        if (Plan.Mode == PveMode.Disenchant)
        {
            var choice = Choice(SalvageLabels, (int)Plan.Salvage.Mode, i =>
                PveAction(() => SetPlan(Plan with { Salvage = Plan.Salvage with { Mode = (SalvageMode)i } })))
                .Id("pve.salvage", "Распыление");
            choice.IsEnabled = !PveActive && _pveLoadError == null;
            setup.Children.Add(PveRow("Обработка", choice).Space(top: 8));
        }
        if (Plan.NeedsRotation)
        {
            var choose = Choice(Profile.Rotations.Select(r => r.Name), PveRotation is {} selected ?
                Profile.Rotations.IndexOf(selected) : -1,
                index => PveAction(() => SetPlan(Plan with { Rotation = Profile.Rotations[index].Name })))
                .Id("pve.rotation", "Сохранённая ротация");
            choose.IsEnabled = !PveActive && !Profile.Rotations.IsEmpty;
            var open = Tool("Открыть конструктор ротаций", Icon.Edit, () => Navigate(Section.Rotations), Blue)
                .Id("pve.editor");
            setup.Children.Add(PveRow("Ротация", Row((-1, choose), (0, open.Space(left: 3)))).Space(top: 8));
            if (!CanPlay && _pveLoadError == null)
            {
                string hint = Profile.Rotations.IsEmpty ? "Сначала добавьте ротацию в конструкторе." :
                    PveRotation == null ? "Сохранённая ротация не найдена. Выберите другую." :
                    "Добавьте хотя бы одно правило в ротацию.";
                setup.Children.Add(Txt(hint, Amber, 13, wrap: true).Id("pve.missing").Space(top: 7));
            }
        }
        setup.Children.Add(Txt(PveDescription(), Muted, 13, wrap: true).Space(top: 9));
        var bagPanel = Plan.Mode == PveMode.Disenchant ? BagPanel() : null;
        UIElement tools = edit;
        if (_narrow && bagPanel != null)
            tools = Inline(Btn("К партии", () => ScrollToPanel(bagPanel), Icon.Down, small: true)
                .Id("pve.toBags").Space(right: 8), edit);
        var settings = PanelBox(Icon.Person, "Профиль сеанса", setup.Space(14, 11, 14, 11), tools);
        var stats = PveStats();
        page.Children.Add(_narrow ? Stack(settings, stats.Space(top: 14))
            : Row((-1, settings), (14, new Border()), (-1, stats)));
        if (bagPanel != null)
            page.Children.Add(bagPanel.Space(top: 14));
        page.Children.Add(PveLog().Space(top: 14));
        return page;
    }

    private Grid PveRow(string caption, FrameworkElement value) =>
        Row((79, Txt(caption, Muted, 13)), (-1, value));

    private ComboBox ExampleChoice()
    {
        ComboBox box = Plan.Mode switch
        {
            PveMode.Disenchant => Choice(["Одинаковые мечи", "Подмена в ячейке", "Нет подтверждения",
                "Смена владельца", "Бой между вещами", "Полные сумки", "Вещь надели", "Повтор результата"],
                (int)Plan.Salvage.Example, i => PveAction(() =>
                    SetPlan(Plan with { Salvage = Plan.Salvage with { Example = (BagExample)i } }))),
            PveMode.Skin => Choice(["Пять туш · три доступны", "Одна чужая туша", "Не хватает навыка",
                "Нет инструмента", "Новый бой во время сбора", "Лимит попыток"], (int)Plan.Hunt.SkinExample, index =>
                ChangeHunt(Plan.Hunt with { SkinExample = (SkinExample)index })),
            _ => Choice(["Полный цикл · волки и кабан", "Два волка и нападение", "Пустая зона",
                "Занятая цель и препятствие", "Гибель и возвращение", "Полные сумки",
                "Элита, группа и границы", "Чужая туша по пути"], (int)Plan.Hunt.HuntExample,
                index => ChangeHunt(Plan.Hunt with { HuntExample = (HuntExample)index }))
        };
        box.IsEnabled = !PveActive && _pveLoadError == null;
        return box.Id("pve.example", "Тестовый пример");
    }

    private void ChangeHunt(HuntPlan plan) => PveAction(() => SetPlan(Plan with { Hunt = plan }));

    private string PveDescription()
    {
        if (Plan.Mode == PveMode.Disenchant)
            return Plan.Salvage.Mode switch
            {
                SalvageMode.Off => "Выберите способ обработки. Пока распыление выключено, все вещи остаются в сумке.",
                SalvageMode.Batch => "Снимите отметки с ненужных строк. Кнопка «Распылить» подтверждает всю партию.",
                _ => "Только находки этого сеанса. Это правило действует также при фарме между боями."
            };
        var h = Plan.Hunt;
        string area = h.FollowRoute && Plan.Mode == PveMode.Hunt ? "маршрут · " + h.Route : $"радиус {h.Radius} м";
        string fresh = Plan.Mode == PveMode.Hunt && Plan.Salvage.Mode == SalvageMode.Fresh ?
            "\nРаспыление · только новая добыча" : "";
        return $"{h.Zone} · {area}\n{h.Species} · до {h.Minutes} мин · резерв {h.Reserve}{fresh}";
    }

    private static Grid PveValue(string name, string value, string id)
    {
        var text = Txt(value, Ink, 13, strong: true, wrap: true).Id("pve." + id);
        text.TextAlignment = TextAlignment.Right;
        var row = Row((-45, Txt(name, Muted, 13, wrap: true)), (-55, text));
        row.MinHeight = 25;
        return row;
    }

    private Border PveStats()
    {
        var run = _trial;
        var content = Stack(PveValue(PveSession.DescribeGoal(Plan), run?.Progress ?? "—", "progress"),
            PveValue("Активное время", (run?.Active ?? TimeSpan.Zero).ToString("hh\\:mm\\:ss"), "time"));
        AddStats(content, run);
        string hint = Plan.Mode switch
        {
            PveMode.Disenchant when Plan.Salvage.Mode == SalvageMode.Off => "Обработка выключена.",
            PveMode.Disenchant when Bag.Count == 0 => "Нет выбранных вещей. Проверьте список и фильтры.",
            PveMode.Disenchant when Plan.Salvage.Mode == SalvageMode.Batch => "Проверьте список и нажмите «Распылить».",
            _ when !CanPlay => "Проверьте настройки профиля.",
            _ => "Нажмите «Запуск», чтобы воспроизвести пример."
        };
        var current = run?.Current ?? hint;
        content.Children.Add(Divider().Space(top: 5));
        content.Children.Add(Txt(current, run?.Report == null ? Muted : Blue, 13, true, true)
            .Id("pve.current").Space(top: 7));
        return PanelBox(Icon.Target, run?.Report == null ? "Цель и результаты" : "Итог сеанса",
            content.Space(14, 9, 14, 11), Txt("Демо", Blue, 13));
    }

    private void AddStats(StackPanel content, PveSession? run)
    {
        if (Plan.Mode == PveMode.Disenchant || Plan.Mode == PveMode.Hunt && Plan.Salvage.Mode == SalvageMode.Fresh)
        {
            SalvageStats(content, run);
            if (Plan.Mode == PveMode.Disenchant) return;
        }
        string kills = run == null || run.Kills == 0 ? "0" :
            string.Join(", ", run.Totals.BySpecies.Select(x => $"{x.Key} ×{x.Value}"));
        if (Plan.Mode != PveMode.Skin)
            content.Children.Add(PveValue("Цели / защита", $"{kills} / {run?.Defenses ?? 0}", "kills"));
        content.Children.Add(PveValue("Туши / кожа", $"{run?.Skinned ?? 0} / {run?.Leather ?? 0}", "skins"));
        content.Children.Add(PveValue("Предметы / кожа в час", run == null ? "—" :
            $"{run.Rate(run.Loot)} / {run.Rate(run.Leather)}", "rates"));
        content.Children.Add(PveValue("Добыча / пропуски", $"{run?.Loot ?? 0} / {run?.Skipped ?? 0}", "loot"));
        content.Children.Add(PveValue("Места / простой", $"{run?.FreeSlots ?? Plan.Hunt.FreeSlots} / {(int)(run?.Idle.TotalSeconds ?? 0)} с", "slots"));
    }

    private StackPanel StepButtons()
    {
        var step = Btn("Шаг", () => TickPve(false), Icon.Arrow, small: true).Id("pve.step");
        var fast = Btn("До итога", () => TickPve(true), Icon.Play, small: true).Id("pve.fast");
        step.IsEnabled = fast.IsEnabled = _trial is { Running: true, WaitingForPlayer: false };
        return Inline(step, fast.Space(left: 7));
    }

    private Border PveLog()
    {
        var log = Stack().Space(14, 9, 14, 9);
        if (_trial == null)
            log.Children.Add(Txt("Источник — локальные тестовые события. Один шаг равен 10 секундам примера. " +
                "«До итога» ускоряет сеанс до завершения или вопроса к вам.", Muted, 13, wrap: true));
        else
        {
            var entries = _trial.Log;
            foreach (var entry in entries.TakeLast(80))
            {
                bool last = entry == entries[^1];
                var line = Row((75, Txt(entry.Active.ToString("hh\\:mm\\:ss"), Muted, 13)),
                    (-1, Txt(entry.Text, last ? Blue : entry.Kind == JournalKind.Skip ? Amber : Ink, 13, last, true)));
                line.MinHeight = 22;
                TextBlock.SetFontFamily(line, new FontFamily("Consolas"));
                log.Children.Add(line);
            }
        }
        var view = Scroll(log.Id("pve.log"));
        view.MaxHeight = 176;
        view.ScrollChanged += (_, e) => { if (e.ExtentHeightChange > 0) view.ScrollToEnd(); };
        var body = Stack(view);
        if (_trial?.LastSkip is {} why)
            body.Children.Add(Txt("Последний пропуск · " + why, Amber, 13, wrap: true).Space(14, 0, 14, 7));
        if (_reportPath != null)
        {
            var path = Txt("Отчёт · Data / Reports / " + Path.GetFileName(_reportPath), Muted, 13, wrap: true)
                .Id("pve.report");
            path.ToolTip = _reportPath;
            body.Children.Add(path.Space(14, 0, 14, 9));
        }
        return PanelBox(Icon.Journal, "Журнал · тестовые события", body, _narrow ? null : StepButtons());
    }
}
