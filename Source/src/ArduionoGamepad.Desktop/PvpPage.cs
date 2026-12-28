using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Logic.Pvp;

namespace ArduionoGamepad.Desktop;

// Выбор учебного режима PvP, роли, карты и параметров серии. Для хода матча см. MatchPage.cs.

internal sealed partial class Dashboard
{
    private static readonly string[] PvpExamples =
    [
        "Обычная серия", "Просроченное приглашение", "Ограничение на вход",
        "Потеря состояния", "Неизвестная карта", "Матч прерван", "Нет подтверждения чести"
    ];

    // Кнопка возврата ведёт в занятый раздел без запуска второй тренировки.
    private Border OtherSession(Section section, string name) =>
        PanelBox(Icon.Pause, "Открыт сеанс " + name,
            Row((-1, Txt("Завершите текущий пример перед запуском другого режима.", Muted, wrap: true)),
                (0, Btn("Вернуться в " + name, () => Navigate(section), Icon.Back).Id("session.return").Space(left: 10)))
            .Space(14, 14, 14, 14));

    // Используем отфильтрованный список режимов вместо привязки текущего индекса к значению перечисления.
    private FrameworkElement PvpTools()
    {
        var modes = ModuleCatalog.Matches.Where(m => Enabled(ModuleCatalog.ForMatch(m.Mode))).ToArray();
        var mode = Choice(modes.Select(m => m.Name), Array.FindIndex(modes, m => m.Mode == MatchPlan.Mode),
            i => SetMatch(MatchPlan with { Mode = modes[i].Mode }))
            .Id("pvp.mode", "Режим PvP");
        mode.Height = 37;
        mode.IsEnabled = !PvpActive && _pvpLoadError == null;
        bool running = _match?.Running == true;
        var run = Btn(running ? "Пауза" : PvpActive ? "Продолжить" : "Запуск",
            () => PvpAction(RunMatch), running ? Icon.Pause : Icon.Play, "Primary").Id("pvp.run");
        run.MinWidth = 126;
        run.IsEnabled = PvpActive ? !_match!.NeedsRefresh : CanStartPvp;
        var stop = Btn("Стоп", () => PvpAction(() => _match?.Stop()), Icon.Stop).Id("pvp.stop");
        stop.IsEnabled = PvpActive;
        stop.MinWidth = 83;
        var line = WithFarmButton(_shortTabs && !_narrow ? mode :
            Row((0, Txt("Режим PvP").Space(right: 10)), (-1, mode)));
        var actions = Inline(run, stop.Space(left: 10));
        if (_narrow)
            return Stack(line, Row((-1, actions), (0, PvpSteps())).Space(top: 10)).Space(10, 10, 10, 10);
        return Row((-1, line), (0, actions.Space(left: 10))).Space(18, InProfession ? 0 : 14, 18, 12);
    }

    // Команды ручного шага и перехода к решению учитывают фазу приглашения.
    private StackPanel PvpSteps()
    {
        var step = Btn("Шаг", () => TickMatch(false), Icon.Arrow, small: true).Id("pvp.step");
        var fast = Btn("До решения", () => TickMatch(true), Icon.Play, small: true).Id("pvp.fast");
        step.IsEnabled = fast.IsEnabled = _match is { Running: true, Phase: not PvpPhase.Invitation };
        return Inline(step, fast.Space(left: 7));
    }

    // Нижняя строка отражает фазу матча даже при переходе на другую страницу.
    private Border PvpStatus()
    {
        var (name, color) = _match?.State switch
        {
            SessionState.Paused => ("На паузе", Amber),
            SessionState.Running when _match!.Waiting => ("Жду решения", Amber),
            SessionState.Running => ("Работает", Green),
            _ => ("Остановлено", "#788394")
        };
        var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Paint(color) };
        var text = Txt(_match?.Current ?? "PvP · учебные матчи", Muted, 13).Id("pvp.action");
        text.ToolTip = text.Text;
        var bar = Frame(Row((0, dot), (0, Txt(name, Muted, 13, true).Id("pvp.state").Space(10, right: 10)),
            (-1, text), (0, Txt("Демонстрационные данные", Muted, 13).Space(left: 10))),
            "#E9EEF5", padding: new Thickness(16, 10, 16, 10));
        bar.CornerRadius = new CornerRadius(0, 0, 9, 9);
        bar.BorderThickness = new Thickness(0, 1, 0, 0);
        bar.BorderBrush = Paint(LineColor);
        return bar;
    }

    // Выводим доступные настройки, текущий матч или итог вместе с журналом.
    private FrameworkElement PvpPage()
    {
        var plan = MatchPlan;
        var page = Stack();
        if ((_pvpLoadError ?? _pvpError) is { } error)
            page.Children.Add(Txt(error, Red, wrap: true).Id("pvp.error").Space(bottom: 10));
        if (_match != null)
        {
            var focus = _match.Selections;
            page.Children.Add(MatchCard(_match, focus));
            if (_match.Frame is { } frame && focus != null)
                page.Children.Add(PvpPair(TeamCard(frame, focus, true), TeamCard(frame, focus, false)).Space(top: 14));
            page.Children.Add(MatchTotals(_match).Space(top: 14));
            if (_match.Results.Count > 0) page.Children.Add(ScoreTable(_match).Space(top: 14));
        }
        if (!PvpActive)
        {
            var setup = PvpPair(PvpProfileBox(plan), PvpOptions(plan));
            if (_match != null) setup.Space(top: 14);
            page.Children.Add(setup);
        }
        page.Children.Add(MatchLog().Space(top: 14));
        return page;
    }

    // Пара карточек меняет расположение при сужении окна.
    private FrameworkElement PvpPair(FrameworkElement left, FrameworkElement right) =>
        _narrow ? Stack(left, right.Space(top: 14)) : Row((-1, left), (14, new Border()), (-1, right));

    // Общая ширина подписей полей PvP.
    private static Grid PvpField(string label, FrameworkElement control) =>
        Row((82, Txt(label, Muted)), (-1, control));

    // Выбираем персонажа, карту или состав, роль и источник подсказок для текущего режима.
    private Border PvpProfileBox(PvpProfile plan)
    {
        var person = Choice(_library.Profiles.Select(p => $"{p.Character} · {p.Spec}"), _library.Current,
            i => Protect(() => SaveLibrary(_library with { Current = i }, "Профиль выбран")))
            .Id("pvp.profile", "Персонаж и специализация");
        var role = Choice(["Боец", "Защитник", "Лекарь"], (int)plan.Role,
            i => SetMatch(plan with { Role = (PvpRole)i })).Id("pvp.role", "Роль в команде");
        bool arena = plan.Mode == PvpMode.Arena;
        var map = arena ? Choice(["2×2", "3×3"], plan.TeamSize - 2, i => SetMatch(plan with { TeamSize = 2 + i }))
            : Choice(new[] { "Флаги · Ветровой перевал", "Базы · Три заставы", "Чередовать карты", "Две очереди сразу" }
                .Take(plan.Mode == PvpMode.Coach ? 2 : 4), (int)(plan.Mode == PvpMode.Coach ? plan.MapAt(1) : plan.Map),
                i => SetMatch(plan with { Map = (BattleMap)i }));
        map.Id("pvp.map", arena ? "Размер команды" : "Поле боя");
        var names = Profile.Rotations.Select(r => r.Name).Prepend("Без подсказок").ToArray();
        int index = plan.Rotation == null ? 0 : PvpRotation is { } saved ? Profile.Rotations.IndexOf(saved) + 1 : -1;
        var rotation = Choice(names, index, i => SetMatch(plan with { Rotation = i == 0 ? null : names[i] }))
            .Id("pvp.rotation", "Сохранённая ротация");
        var editor = Tool("Открыть конструктор ротаций", Icon.Edit, () => Navigate(Section.Rotations), Blue)
            .Id("pvp.editor");
        var fields = Stack(
            PvpField("Профиль", person),
            PvpField(arena ? "Команды" : "Карта", map).Space(top: 8),
            PvpField("Роль", role).Space(top: 8),
            PvpField("Ротация", Available(Section.Rotations) ? Row((-1, rotation), (0, editor.Space(left: 3))) : rotation).Space(top: 8));
        map.IsEnabled = role.IsEnabled = rotation.IsEnabled = _pvpLoadError == null;
        if (plan.Rotation != null && PvpRotation is not { Rules.Length: > 0 })
            fields.Children.Add(Txt("Ротация отсутствует или пуста. Выберите другую или отключите подсказки.",
                Amber, 13, wrap: true).Id("pvp.missing").Space(top: 8));
        return PanelBox(Icon.Person, "Профиль PvP", fields.Space(14, 12, 14, 12), Txt("Демо", Muted, 13));
    }

    // Для помощника показываем задачу, для серии и арены добавляем параметры нескольких матчей.
    private Border PvpOptions(PvpProfile plan)
    {
        if (plan.Mode == PvpMode.Coach)
        {
            string goal = plan.MapAt(1) == BattleMap.Flags
                ? "Сопроводите союзника, проследите за передачей флага и выберите цель для перехвата."
                : "Разберите защиту мельницы, захват карьера и возвращение пристани.";
            string role = plan.Role switch
            {
                PvpRole.Healer => "Лекарь помогает раненому союзнику или флагоносцу.",
                PvpRole.Guard => "Защитник прикрывает группу от бойца противника.",
                _ => "Боец следует метке отряда. Свою цель можно выбрать вручную."
            };
            var exercise = Stack(Txt(plan.MapTitle(1), Ink, 14, true, true).Id("pvp.mapName"),
                Txt(goal, Ink, wrap: true).Space(top: 8), Txt(role, Muted, 13, wrap: true).Space(top: 9),
                Divider().Space(top: 10, bottom: 9),
                Txt("Один матч без очереди. Вы выбираете тактику и цель, затем нажимаете «Шаг».",
                    Muted, 13, wrap: true));
            return PanelBox(Icon.Target, "Задача тренировки", exercise.Space(14, 12, 14, 12),
                _narrow ? null : PvpSteps());
        }
        bool arena = plan.Mode == PvpMode.Arena;
        var examples = PvpExamples.Take(arena ? PvpExamples.Length - 1 : PvpExamples.Length).ToArray();
        var sample = Choice(examples, (int)plan.Example >= examples.Length ? 0 : (int)plan.Example,
            i => SetMatch(plan with { Example = (MatchExample)i })).Id("pvp.example", "Пример серии");
        var limit = Choice(Enumerable.Range(1, 10).Select(n => n.ToString()), plan.Limit - 1,
            i => SetMatch(plan with { Limit = 1 + i })).Id("pvp.limit", "Лимит матчей");
        var auto = Check("Принимать приглашение в примере", plan.AutoAccept,
            enabled => SetMatch(plan with { AutoAccept = enabled })).Id("pvp.auto");
        var fields = Stack(PvpField("Пример", sample), PvpField("Матчи", limit).Space(top: 8));
        if (!arena)
        {
            int[] targets = [0, 100, 180, 300, 500, 1000];
            if (!targets.Contains(plan.HonorGoal)) targets = [.. targets, plan.HonorGoal];
            var honors = Choice(targets.Select(n => n == 0 ? "Без цели" : n.ToString()),
                Array.IndexOf(targets, plan.HonorGoal), i => SetMatch(plan with { HonorGoal = targets[i] }))
                .Id("pvp.honorGoal", "Цель по чести за серию");
            fields.Children.Add(PvpField("Честь", honors).Space(top: 8));
        }
        fields.Children.Add(auto.Space(top: 12));
        fields.Children.Add(Txt(plan.DualQueue ? "Вход по первому приглашению. Вторая заявка снимается после принятия."
            : arena ? "До конца раунда без воскрешения. Честь за поля боя здесь не начисляется."
            : "Действует первый достигнутый предел. Учитывается только подтверждённая честь.",
            Muted, 13, wrap: true).Space(top: 9));
        fields.IsEnabled = _pvpLoadError == null;
        return PanelBox(Icon.Target, "Параметры серии", fields.Space(14, 12, 14, 12),
            _narrow ? null : PvpSteps());
    }
}
