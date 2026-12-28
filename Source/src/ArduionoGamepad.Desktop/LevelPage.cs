using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

// Настройки и итоги совмещённой прокачки. Время занятия и ожидания показывается раздельно.

internal sealed partial class Dashboard
{
    // Показываем уровень, заработанный опыт и раздельные длительности этапов.
    private void LevelStats(StackPanel content, PveSession? run)
    {
        var book = run?.Book ?? Checkpoint ?? new QuestProgress();
        var totals = run?.LevelResults;
        content.Children.Add(PveValue("Уровень · опыт", $"{book.Level} · {book.Xp}/1000", "level"));
        content.Children.Add(PveValue("Группа / итог", $"{run?.PhaseName ?? "Вне очереди"} / {run?.CompletedTrips ?? 0}", "group"));
        content.Children.Add(PveValue("Жду / работаю",
            $"{(int)(totals?.QueueWait.TotalSeconds ?? 0)} с / {(int)(totals?.Work.TotalSeconds ?? 0)} с", "workTime"));
        string objective = Plan.UsesQuests ? $"{book.Completed}/2 · {book.Items}/5" : $"{run?.Kills ?? 0} / {run?.Defenses ?? 0}";
        content.Children.Add(PveValue(Plan.UsesQuests ? "Задания / предметы" : "Цели / защита", objective, "workProgress"));
        content.Children.Add(PveValue("Кожа / распылено", $"{run?.Leather ?? 0} / {run?.Disenchanted ?? 0}", "workLoot"));
    }

    // Поясняем, какое занятие было приостановлено ради группы и с какого шага оно продолжится.
    private Border LevelPanel()
    {
        var run = _trial;
        var reset = Btn("Сбросить пример", () => PveAction(() =>
        {
            _pveStore.SaveProgress(Plan, null);
            _trial = null;
            _reportPath = null;
        }), Icon.Reset, small: true).Id("pve.level.reset");
        reset.IsEnabled = !PveActive && Checkpoint != null;
        var finish = Btn("Завершить после текущего", () => PveAction(() => run?.FinishAfterCurrent()),
            Icon.Stop, small: true).Id("pve.level.finish");
        finish.IsEnabled = run is { Running: true, Phase: not DungeonPhase.None } && !run.DungeonResults.FinishAfterCurrent;
        var summary = run?.LevelResults;
        var before = summary?.SavedStep ?? "Приглашение ещё не поступило";
        var after = summary?.ResumedStep ?? (run?.Report == null ? "Ожидаю сверки" : "Продолжения не было");
        var content = Stack(
            Row((125, Txt("Приглашение", Muted, 13)), (-1, Txt(before, Ink, 13, wrap: true).Id("pve.savedStep"))),
            Row((125, Txt("Возврат", Muted, 13)), (-1, Txt(after, Ink, 13, wrap: true).Id("pve.resumedStep"))).Space(top: 5));
        if (run != null)
        {
            string mats = string.Join(", ", run.Materials.Select(x => $"{x.Key} ×{x.Value}"));
            content.Children.Add(Txt($"Проверок сумок · {summary!.InventoryChecks}   •   Получено опыта · {run.Experience}" +
                (mats.Length > 0 ? "   •   " + mats : ""), Blue, 13, wrap: true).Space(top: 7));
        }
        else
            content.Children.Add(Txt("Один поиск и одна задача. Пересекающееся время учтено один раз. " +
                "После выхода проверяются уровень, журнал и сумки.", Muted, 13, wrap: true).Space(top: 7));
        return PanelBox(Icon.Group, "Задача в очереди", content.Space(14, 9, 14, 11), PveActive ? finish : reset);
    }

    // При расхождении сумок требуется решение по дальнейшей работе без распыления.
    private Border BagDecisionPanel(PveSession run)
    {
        var proceed = Btn("Продолжить без распыления", () => PveAction(run.ContinueWithoutSalvage),
            Icon.Check, "Primary", small: true).Id("pve.withoutSalvage");
        proceed.IsEnabled = run.Running;
        var row = Stack(Txt("Нет подтверждения начатой вещи. Повтор и следующие операции с вещами заблокированы. " +
            "Можно продолжить основную задачу или нажать «Стоп».", Amber, wrap: true), proceed.Space(top: 8));
        proceed.HorizontalAlignment = HorizontalAlignment.Left;
        return PanelBox(Icon.Warning, "Проверьте сумки · демо", row.Space(14, 9, 14, 11));
    }
}

/// <summary>Раздел формы совместной прокачки до 40-го уровня.</summary>
internal sealed partial class PveForm
{
    // Показываем выбор занятия на время очереди и параметры обработки новой добычи.
    private void LevelFields(LevelPlan plan)
    {
        Card("Прокачка до 40-го уровня",
            Option("work", "В ожидании группы", (int)plan.Job, "Квесты", "Фарм выбранных мобов"),
            Flag("autoGroup", "Принимать приглашение автоматически", plan.AutoAccept),
            Flag("levelSkin", "Снимать шкуры после боя", plan.Skin),
            Flag("levelFresh", "Только новая добыча · распыление", plan.Fresh));
        Children.Add(Txt("Группа · боец, «Янтарные штольни». Режим берёт зону и цепочку из квестов, виды и радиус " +
            "из фарма, фильтры из распыления. Выбранная задача действует до приглашения и возобновляется только после сверки. " +
            "Цель этого профиля — 40-й уровень. Настройки самостоятельных режимов сохраняются.",
            Muted, 13, wrap: true).Space(top: 12));
    }

    // Получаем только план совмещения, сохраняя остальные настройки профиля.
    private LevelPlan ReadLevelPlan() => _profile.Leveling with
    {
        Job = (SideJob)Index("work"), AutoAccept = EnabledField("autoGroup"),
        Skin = EnabledField("levelSkin"), Fresh = EnabledField("levelFresh")
    };
}
