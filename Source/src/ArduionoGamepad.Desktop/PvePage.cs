using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

// Команды PvE, выбор профиля и сводка результатов. Отдельные формы подключаются по выбранному режиму.

internal sealed partial class Dashboard
{
    // При отсутствии тренировки этого вида показываем остановленное состояние.
    private SessionState PveState => _trial?.State ?? SessionState.Stopped;

    // Одна и та же библиотека персонажей связывает профессии, бои и ротации.
    private ComboBox TrialProfile() =>
        Choice(_library.Profiles.Select(p => p.Character + " · " + p.Spec), _library.Current,
            index => Protect(() => SaveLibrary(_library with { Current = index }, "Профиль выбран")))
            .Id("pve.profile", "Персонаж и специализация");

    // Для профессий выбираем персонажа, для боевой страницы только видимые режимы PvE.
    private FrameworkElement TrialSelector()
    {
        if (IsCraft(Plan.Mode))
        {
            if (!InCraft || TrialElsewhere)
                return Btn(CraftName(Plan.Mode), ShowTrial, Icon.Back, "Flat", Blue).Id("craft.return");
            var people = TrialProfile();
            people.Height = 37;
            people.IsEnabled = _pveForm == null;
            return Row((0, Txt("Персонаж").Space(right: 10)), (-1, people));
        }
        var choices = ModuleCatalog.Combat.Where(item => Enabled(CombatKey(item.Mode))).ToArray();
        int selected = Array.FindIndex(choices, item => item.Mode == Plan.Mode);
        var modes = Choice(choices.Select(x => x.Name), selected, index => PveAction(() =>
        {
            var next = Plan with { Mode = choices[index].Mode };
            // Материализуем стартовый образец только при явном выборе режима.
            SetPlan(next.IsRoute ? next.WithRoutes(next.Routes) : next);
            _body.ScrollToTop();
        })).Id("pve.mode", "Режим PvE");
        modes.Height = 37;
        modes.IsEnabled = !PveActive && _pveForm == null && _pveLoadError == null;
        if (_shortTabs && !_narrow) return modes;
        return Row((0, Txt("Режим PvE").Space(right: 10)), (-1, modes));
    }

    // У обоих разделов общие команды и таймер. Вне своего раздела активная задача остаётся доступна.
    private FrameworkElement PveTools()
    {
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
        var line = WithFarmButton(TrialSelector());
        return _narrow ? Stack(line, Row((-1, actions), (0, StepButtons())).Space(top: 10)).Space(10, InProfession ? 0 : 10, 10, 10)
            : Row((-1, line), (0, actions.Space(left: 10))).Space(18, InProfession ? 0 : 14, 18, 12);
    }

    // Связываем доступные команды со статусом таймера и ожиданием ответа игрока.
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
        string labelMode = IsCraft(Plan.Mode) ? CraftName(Plan.Mode) : "PvE";
        var action = Txt(_trial?.Current ?? labelMode + " · локальные примеры", Muted, 13).Id("pve.action");
        action.ToolTip = action.Text;
        var bar = Frame(Row((0, dot), (0, Txt(label, Muted, 13, true).Id("pve.state").Space(10, right: 10)),
            (-1, action), (0, Txt("Демонстрационные данные", Muted, 13).Space(left: 10))),
            "#E9EEF5", padding: new Thickness(16, 10, 16, 10));
        bar.CornerRadius = new CornerRadius(0, 0, 9, 9);
        bar.BorderBrush = Paint(LineColor);
        bar.BorderThickness = new Thickness(0, 1, 0, 0);
        return bar;
    }

    // Вместо обзора показываем открытый черновик. Сводка зависит от режима и ширины окна.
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

        if (_trial is { Question: not QuestPrompt.None } quest)
            page.Children.Add(QuestDecision(quest).Space(bottom: 14));
        if (_trial is { WaitingForPlayer: true, Phase: DungeonPhase.Invitation or DungeonPhase.Mechanic } invite)
            page.Children.Add(DungeonDecision(invite).Space(bottom: 14));
        if (_trial is { BagDecision: true } uncertain)
            page.Children.Add(BagDecisionPanel(uncertain).Space(bottom: 14));

        var edit = Btn(Plan.IsRoute ? "Изменить" : "Параметры", () => EditPve(), Icon.Edit, small: true).Id("pve.edit");
        edit.IsEnabled = !PveActive && _pveLoadError == null && (!Plan.IsRoute || Plan.Routes.Active != null);
        var setup = Stack();
        if (!InCraft)
            setup.Children.Add(PveRow("Профиль", TrialProfile()));
        if (Plan.Mode is PveMode.Skin or PveMode.SkinRoute)
        {
            var method = Choice(["После боя игрока", "Фарм кожи по маршруту"],
                Plan.SkinByRoute ? 1 : 0, i => PveAction(() =>
                {
                    var next = Plan with { Mode = i == 1 ? PveMode.SkinRoute : PveMode.Skin };
                    SetPlan(next.IsRoute ? next.WithRoutes(next.Routes) : next);
                })).Id("skin.method", "Способ сбора кожи");
            method.IsEnabled = !PveActive && _pveLoadError == null;
            setup.Children.Add(PveRow("Способ", method));
        }
        double gap = setup.Children.Count > 0 ? 8 : 0;
        setup.Children.Add(Plan.IsRoute ? PveRow("Маршрут", RouteChoice()).Space(top: gap) :
            PveRow("Пример", ExampleChoice()).Space(top: gap));
        if (Plan.Mode == PveMode.Disenchant)
        {
            var choice = Choice(SalvageLabels, (int)Plan.Salvage.Mode, i =>
                PveAction(() => SetPlan(Plan with { Salvage = Plan.Salvage with { Mode = (SalvageMode)i } })))
                .Id("pve.salvage", "Распыление");
            choice.IsEnabled = !PveActive && _pveLoadError == null;
            setup.Children.Add(PveRow("Обработка", choice).Space(top: 8));
        }
        if (Plan.Combined)
        {
            var task = Choice(["Квесты", "Фарм выбранных мобов"], (int)Plan.Leveling.Job,
                i => PveAction(() => SetPlan(Plan with { Leveling = Plan.Leveling with { Job = (SideJob)i } })))
                .Id("pve.work", "Задача в ожидании группы");
            task.IsEnabled = !PveActive && _pveLoadError == null;
            setup.Children.Add(PveRow("Задача", task).Space(top: 8));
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
            FrameworkElement rotation = Available(Section.Rotations) ? Row((-1, choose), (0, open.Space(left: 3))) : choose;
            setup.Children.Add(PveRow("Ротация", rotation).Space(top: 8));
        }
        setup.Children.Add(Txt(PveDescription(), Muted, 13, wrap: true).Space(top: 9));
        var bagPanel = Plan.Mode == PveMode.Disenchant ? BagPanel() : null;
        UIElement? tools = InCraft ? null : edit;
        if (_narrow && bagPanel != null)
            tools = Btn("К партии", () => ScrollToPanel(bagPanel), Icon.Down, small: true).Id("pve.toBags");
        var picture = Plan.Mode switch
        {
            PveMode.Skin or PveMode.SkinRoute => Icon.Skin,
            PveMode.ClothRoute => Icon.Tailor,
            PveMode.Disenchant => Icon.Disenchant,
            _ => Icon.Person
        };
        var settings = PanelBox(picture,
            InCraft ? CraftName(Plan.Mode) : "Профиль сеанса", setup.Space(14, 11, 14, 11), tools);
        var stats = PveStats();
        if (!PveActive && _pveLoadError == null)
            page.Children.Add(ReadinessPanel(bagPanel).Space(bottom: 12));
        page.Children.Add(_narrow ? Stack(settings, stats.Space(top: 14))
            : Row((-1, settings), (14, new Border()), (-1, stats)));
        if (Plan.IsRoute)
            page.Children.Add(RoutePanel().Space(top: 14));
        if (bagPanel != null)
        {
            page.Children.Add(ItemRulesPanel().Space(top: 14));
            page.Children.Add(bagPanel.Space(top: 14));
        }
        if (Plan.Mode == PveMode.Quest)
            page.Children.Add(QuestPanel().Space(top: 14));
        if (Plan.Combined)
            page.Children.Add(LevelPanel().Space(top: 14));
        else if (Plan.UsesQueue)
            page.Children.Add(DungeonPanel().Space(top: 14));
        page.Children.Add(PveLog().Space(top: 14));
        return page;
    }

    // Выравниваем подпись и поле параметра в карточке.
    private Grid PveRow(string caption, FrameworkElement value) =>
        Row((79, Txt(caption, Muted, 13)), (-1, value));

    // Меняем сценарий только выбранного занятия. Список примеров зависит от формы.
    private ComboBox ExampleChoice()
    {
        ComboBox box = Plan.Mode switch
        {
            PveMode.Leveling => Choice(["Возврат к задаче", "Группа распалась", "При распылении",
                "Нет результата вещи", "Подмена в сумке", "Уровень 40 внутри", "Прерванный поход",
                "Сдано вручную в походе"], (int)Plan.Leveling.Example, i =>
                    PveAction(() => SetPlan(Plan with { Leveling = Plan.Leveling with { Example = (LevelExample)i } }))),
            PveMode.Queue or PveMode.Dungeon => DungeonExamples(),
            PveMode.Quest => Choice(["Полная цепочка", "Сверка · было 3/5, стало 4/5", "Уже сдано вручную",
                "Не хватает обязательной цели", "Предмет не выпал", "Неизвестная механика",
                "Уровень уже достигнут", "Повтор событий"], (int)Plan.Quest.Example, i =>
                    PveAction(() => SetPlan(Plan with { Quest = Plan.Quest with { Example = (QuestExample)i } }))),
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

    // Сохраняем изменённые параметры охоты через общий контроллер.
    private void ChangeHunt(HuntPlan plan) => PveAction(() => SetPlan(Plan with { Hunt = plan }));

    // Краткое пояснение действующей цели, настроек и ограничений выбранного режима.
    private string PveDescription()
    {
        if (Plan.IsRoute) return RouteDescription();
        if (Plan.Combined)
        {
            string context = Plan.UsesQuests ? $"{Plan.Quest.Zone} · {Plan.Quest.Story.Name}" : $"{Plan.Hunt.Zone} · {Plan.Hunt.Species}";
            return context + "\nБоец · " + DungeonPlan.Mine + (Plan.Leveling.AutoAccept ? " · автопринятие" : " · уведомление");
        }
        if (Plan.UsesQueue)
        {
            var d = Plan.Dungeon;
            string maps = d.Random ? "Случайное подземелье" : string.Join(", ", d.Maps);
            return $"{d.RoleName} · {maps}\n" + (d.AutoAccept ? "Автопринятие разрешено" : "Уведомлять о приглашении");
        }
        if (Plan.Mode == PveMode.Quest)
            return $"{Plan.Quest.Zone} · {Plan.Quest.Story.Name}\nНаграда · {RewardName(Plan.Quest.Preference)}" +
                (Plan.Quest.Skin ? " · снятие шкур" : "");
        if (Plan.Mode == PveMode.Disenchant)
            return Plan.Salvage.Mode switch
            {
                SalvageMode.Off => "Выберите способ обработки. Пока распыление выключено, все вещи остаются в сумке.",
                SalvageMode.Batch => "Снимите отметки с ненужных строк. Кнопка «Распылить» подтверждает всю партию.",
                _ => "Только находки этого сеанса. Это правило действует также при фарме между боями."
            };
        var h = Plan.Hunt;
        if (Plan.Mode == PveMode.Skin)
            return $"После боя игрока · {h.Zone} · радиус {h.Radius} м\n{h.Species} · до {h.Minutes} мин · резерв {h.Reserve}";
        string area = h.FollowRoute && Plan.Mode == PveMode.Hunt ? "маршрут · " + h.Route : $"радиус {h.Radius} м";
        string fresh = Plan.Mode == PveMode.Hunt && Plan.Salvage.Mode == SalvageMode.Fresh ?
            "\nРаспыление · только новая добыча" : "";
        return $"{h.Zone} · {area}\n{h.Species} · до {h.Minutes} мин · резерв {h.Reserve}{fresh}";
    }

    // Отдаём значению стабильный идентификатор для проверки результатов на странице.
    private static Grid PveValue(string name, string value, string id)
    {
        var text = Txt(value, Ink, 13, strong: true, wrap: true).Id("pve." + id);
        text.TextAlignment = TextAlignment.Right;
        var row = Row((-45, Txt(name, Muted, 13, wrap: true)), (-55, text));
        row.MinHeight = 25;
        return row;
    }

    // Отделяем текущий прогресс, цель и итоги только что завершённого примера.
    private Border PveStats()
    {
        var run = _trial;
        var content = Stack(PveValue(PveSession.DescribeGoal(Plan), run?.Progress ?? "—", "progress"),
            PveValue("Активное время", (run?.Active ?? TimeSpan.Zero).ToString("hh\\:mm\\:ss"), "time"));
        if (run is { Profile.NeedsRotation: true })
            content.Children.Add(PveValue("Эффекты / время боя в демо",
                $"{run.AppliedEffects} / {run.CombatTime.TotalSeconds:0.#} с", "combat"));
        AddStats(content, run);
        string hint = Plan.Mode switch
        {
            PveMode.Disenchant when Plan.Salvage.Mode == SalvageMode.Off => "Обработка выключена.",
            PveMode.Disenchant when Bag.Count == 0 => "Нет выбранных вещей. Проверьте список и фильтры.",
            PveMode.Disenchant when Plan.Salvage.Mode == SalvageMode.Batch => "Проверьте список и нажмите «Распылить».",
            PveMode.Leveling when Plan.Leveling.BagExample && !Plan.Leveling.Fresh =>
                "В параметрах прокачки включите «Только новая добыча» для примера с вещами.",
            _ when !CanPlay => "Проверьте настройки профиля.",
            _ => "Нажмите «Запуск», чтобы воспроизвести пример."
        };
        var current = run?.Current ?? hint;
        var message = Txt(current, run?.Report == null ? Muted : Blue, 13, true, true).Id("pve.current");
        if (run?.Report != null)
        {
            // В узком окне причина остановки должна читаться до длинной таблицы итогов.
            content.Children.Insert(0, message.Space(bottom: 7));
            content.Children.Insert(1, Divider().Space(bottom: 5));
        }
        else
        {
            content.Children.Add(Divider().Space(top: 5));
            content.Children.Add(message.Space(top: 7));
        }
        return PanelBox(Icon.Target, run?.Report == null ? "Цель и результаты" : "Итог сеанса",
            content.Space(14, 9, 14, 11), Txt("Демо", Blue, 13));
    }

    // Добавляем показатели конкретного сценария, исключая чужие счётчики.
    private void AddStats(StackPanel content, PveSession? run)
    {
        if (Plan.IsRoute)
        {
            RouteStats(content, run);
            return;
        }
        if (Plan.Combined)
        {
            LevelStats(content, run);
            return;
        }
        if (Plan.UsesQueue)
        {
            DungeonStats(content, run);
            return;
        }
        if (Plan.Mode == PveMode.Quest)
        {
            QuestStats(content, run);
            return;
        }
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

    // Один шаг и ускоренное воспроизведение недоступны во время ожидания ручного решения.
    private StackPanel StepButtons()
    {
        var step = Btn("Шаг", () => TickPve(false), Icon.Arrow, small: true).Id("pve.step");
        var fast = Btn("До итога", () => TickPve(true), Icon.Play, small: true).Id("pve.fast");
        step.IsEnabled = fast.IsEnabled = _trial is { Running: true, WaitingForPlayer: false };
        return Inline(step, fast.Space(left: 7));
    }

    // Показываем ход этого примера и путь к сохранённому результату при его наличии.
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
        if (_reportPath != null && _trial?.Report != null)
        {
            var path = Txt("Отчёт · Data / Reports / " + Path.GetFileName(_reportPath), Muted, 13, wrap: true)
                .Id("pve.report");
            path.ToolTip = _reportPath;
            body.Children.Add(path.Space(14, 0, 14, 9));
        }
        return PanelBox(Icon.Journal, "Журнал · тестовые события", body, _narrow || Plan.IsRoute && PveActive && !(InCraft && _craftJournal) ? null : StepButtons());
    }
}
