using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

// Редактирование цепочки, показ прогресса и ответы на вопросы, которые требуют решения пользователя.

internal sealed partial class Dashboard
{
    // Переводим способ выбора награды в русскую подпись формы.
    private static string RewardName(Reward reward) => reward switch
    {
        Reward.Weapon => "оружие", Reward.Armor => "броня", _ => "выбирает игрок"
    };

    // Текущие отметки задания учитывают ранее сохранённый прогресс выбранного примера.
    private QuestProgress? Checkpoint => _pveLoadError == null ? _pveStore.Progress(Plan) : null;

    // Различаем уже пройденные шаги и результаты только текущего сеанса.
    private void QuestStats(StackPanel content, PveSession? run)
    {
        var book = run?.Book ?? Checkpoint ?? QuestProgress.Initial(Plan.Quest.Example);
        content.Children.Add(PveValue("Уровень · опыт", $"{book.Level} · {book.Xp}/1000", "level"));
        content.Children.Add(PveValue("Опыт / в час", $"{run?.Experience ?? 0} / {run?.Rate(run.Experience) ?? "—"}", "xp"));
        content.Children.Add(PveValue("Задания / предметы", $"{book.Completed}/2 · {book.Items}/5", "questCounts"));
        if (Plan.Quest.Skin)
            content.Children.Add(PveValue("Туши / кожа", $"{run?.Skinned ?? 0} / {run?.Leather ?? 0}", "questSkins"));
        if (Plan.Salvage.Mode == SalvageMode.Fresh)
            SalvageStats(content, run);
        string next = run?.QuestInstruction ?? (book.Level >= Plan.Quest.Target ?
            "Целевой уровень достигнут" : book.Instruction(Plan.Quest.Story));
        content.Children.Add(PveValue("Следующий шаг", next, "questNext"));
    }

    // Выводим ближайшее действие в выбранной истории и команды работы с прогрессом.
    private Border QuestPanel()
    {
        var story = Plan.Quest.Story;
        var reset = Btn("Сбросить пример", () => PveAction(() =>
        {
            _pveStore.SaveProgress(Plan, null);
            _trial = null;
            _reportPath = null;
        }), Icon.Reset, small: true).Id("pve.quest.reset");
        reset.IsEnabled = !PveActive && Checkpoint != null;
        var a = Txt($"1. {story.First} · 2 волка и 5 предметов «{story.Token}». Взять и сдать у персонажа «{story.Giver}».",
            Muted, 13, wrap: true);
        var b = Txt($"2. {story.Second} · волк, объект «{story.Object}», разговор с персонажем «{story.Contact}». Для сдачи нужно завершить первое задание.",
            Muted, 13, wrap: true);
        var note = Txt(Checkpoint == null ? "Локальный журнал · начало тестового примера" :
            "Прогресс сохранён · при запуске будет сверка с журналом примера", Blue, 13, wrap: true).Id("pve.quest.saved");
        return PanelBox(Icon.Journal, story.Name, Stack(a, b.Space(top: 6), note.Space(top: 7)).Space(14, 10, 14, 11), reset);
    }

    // Кнопки ответа зависят от причины ожидания и допустимого выбора награды.
    private Border QuestDecision(PveSession run)
    {
        Button Answer(string label, string id, Reward reward = Reward.Ask)
        {
            var button = Btn(label, () => PveAction(() => run.AnswerQuest(reward)),
                Icon.Check, "Primary", small: true).Id("pve.answer." + id);
            button.IsEnabled = run.Running;
            return button;
        }
        var commands = run.Question == QuestPrompt.ChooseReward
            ? Inline(Answer("Оружие", "weapon", Reward.Weapon), Answer("Броня", "armor", Reward.Armor).Space(left: 8))
            : Inline(Answer(run.Question == QuestPrompt.Mechanic ? "Объект активирован" : "Предмет получен", "confirm"));
        return PanelBox(Icon.Warning, "Нужно решение игрока", Stack(
            Txt(run.Current, Amber, wrap: true), commands.Space(top: 9)).Space(14, 10, 14, 12));
    }
}

/// <summary>Поля зоны и параметров цепочки внутри единого редактора.</summary>
internal sealed partial class PveForm
{
    // Связываем выбор истории, цель уровня и предел попыток сбора.
    private void QuestFields(QuestPlan plan)
    {
        Card("Маршрут заданий", Entry("questZone", "Стартовая зона", plan.Zone),
            Option("chain", "Цепочка", (int)plan.Chain, Enum.GetValues<Trail>().Select(t => QuestStory.For(t).Name).ToArray()),
            Entry("level", "Целевой уровень · 1–90", plan.Target),
            Entry("drops", "Попыток при отсутствии предмета · 1–20", plan.Attempts),
            Option("reward", "Предпочтение награды", (int)plan.Preference, "Спросить игрока", "Оружие", "Броня"),
            Flag("questSkin", "Снимать шкуры после боя", plan.Skin));
        Children.Add(Txt("В примере два задания в одной зоне. Персонаж начинает с уровня 39. " +
            "За оба задания можно получить 1000 опыта. После цепочки новая зона не выбирается автоматически.",
            Muted, 13, wrap: true).Space(top: 10));
    }

    // Готовим копию условий прохождения, не подменяя подтверждённый прогресс.
    private QuestPlan ReadQuest() => _profile.Quest with
    {
        Zone = Value("questZone"), Chain = (Trail)Index("chain"), Target = Number("level"),
        Attempts = Number("drops"), Preference = (Reward)Index("reward"), Skin = EnabledField("questSkin")
    };
}
