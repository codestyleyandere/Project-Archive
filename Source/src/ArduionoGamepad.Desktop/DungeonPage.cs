using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

// Страница очереди и похода. Здесь собраны выбор роли, решения по приглашению и показатели группы.

internal sealed partial class Dashboard
{
    // Предлагаем примеры для очереди или похода с группой по отдельности.
    private ComboBox DungeonExamples()
    {
        bool group = Plan.Mode == PveMode.Dungeon;
        var items = new List<(DungeonExample Key, string Name)>
        {
            (DungeonExample.Series, "Серия · срок, итог, прерывание"),
            (DungeonExample.Ordinary, "Обычный поход"),
            (DungeonExample.Expired, "Приглашение истекло"),
            (DungeonExample.GroupRejected, "Группа распалась до входа"),
            (DungeonExample.RoleUnavailable, "Роль недоступна"),
            (DungeonExample.Restricted, "Запрет повторной регистрации"),
            (DungeonExample.Interrupted, "Поход прерван")
        };
        if (group)
        {
            items.Add((DungeonExample.Death, "Гибель и возвращение"));
            items.Add((DungeonExample.Mechanic, "Неизвестный механизм"));
            items.Add((DungeonExample.OtherMap, "Неподдерживаемая карта"));
        }
        var plan = Plan.Dungeon;
        var selected = group ? plan.RouteExample : plan.QueueExample;
        return Choice(items.Select(x => x.Name), items.FindIndex(x => x.Key == selected), i =>
        {
            var change = group ? plan with { RouteExample = items[i].Key } : plan with { QueueExample = items[i].Key };
            PveAction(() => SetPlan(Plan with { Dungeon = change }));
        });
    }

    // Собираем счётчики регистрации, времени и подтверждённых прохождений.
    private void DungeonStats(StackPanel content, PveSession? run)
    {
        var numbers = run?.DungeonResults;
        content.Children.Add(PveValue("Состояние", run?.PhaseName ?? "Вне очереди", "phase"));
        content.Children.Add(PveValue("Регистраций", $"{numbers?.Registrations ?? 0}", "registrations"));
        content.Children.Add(PveValue("Истекло / отказов", $"{numbers?.Expired ?? 0} / {numbers?.Rejected ?? 0}", "expired"));
        content.Children.Add(PveValue("Прервано / смертей", $"{numbers?.Interrupted ?? 0} / {run?.Deaths ?? 0}", "interrupted"));
        content.Children.Add(PveValue("Ожидание / внутри",
            $"{(int)(numbers?.Waiting.TotalSeconds ?? 0)} с / {(int)(numbers?.Inside.TotalSeconds ?? 0)} с", "duration"));
    }

    // Выбираем ручное решение по активной фазе приглашения или механики.
    private Border DungeonDecision(PveSession run)
    {
        Button Command(string name, string id, Action act, bool primary = false)
        {
            var button = Btn(name, () => PveAction(act), primary ? Icon.Check : null,
                primary ? "Primary" : null, small: true).Id("pve.dungeon." + id);
            button.IsEnabled = run.Running;
            return button;
        }
        bool invite = run.Phase == DungeonPhase.Invitation;
        var actions = invite ? Inline(
            Command("Принять", "accept", () => run.AnswerInvite(true), true),
            Command("Отклонить", "decline", () => run.AnswerInvite(false)).Space(left: 8),
            Command("Срок истёк", "expire", () => run.AnswerInvite(false, true)).Space(left: 8))
            : Inline(Command("Механизм пройден", "mechanic", run.ConfirmMechanic, true));
        return PanelBox(Icon.Group, invite ? "Приглашение · демо" : "Нужно решение игрока",
            Stack(Txt(run.Current, Amber, wrap: true), actions.Space(top: 8)).Space(14, 10, 14, 12));
    }

    // Показываем ход очереди и обрабатываем просьбу завершить серию после похода.
    private Border DungeonPanel()
    {
        var run = _trial;
        bool last = run?.DungeonResults.FinishAfterCurrent == true;
        var finish = Btn(last ? "Повтор выключен" : "Завершить после текущего", () => PveAction(() =>
            run?.FinishAfterCurrent()), Icon.Stop, small: true).Id("pve.dungeon.finish");
        finish.IsEnabled = run?.Running == true && !last;
        string note = Plan.Mode == PveMode.Queue
            ? "Выберите любую роль. После входа персонажем управляет игрок. В демо итог поступает из тестового примера."
            : "Поддерживаются только «Янтарные штольни» и роль бойца. Вход → сбор группы → ворота → нижний зал → выход. На другой карте или при неизвестной механике нужен игрок.";
        var map = run?.CurrentMap == null ? "" : $"Карта · {run.CurrentMap}\n";
        return PanelBox(Icon.Group, Plan.Mode == PveMode.Queue ? "Только очередь" : "Маршрут группы",
            Txt(map + note, Muted, 13, wrap: true).Space(14, 10, 14, 12), finish);
    }
}

/// <summary>Часть общей формы, отвечающая за параметры подземелья.</summary>
internal sealed partial class PveForm
{
    // Разделяем выбор карты, роли, количества походов и принятия приглашения.
    private void DungeonFields(DungeonPlan plan)
    {
        Card("Поиск группы",
            Option("role", "Роль", (int)plan.Role, "Боец", "Танк", "Лекарь"),
            Entry("limit", "Лимит подтверждённых походов · 1–20", plan.Limit),
            Flag("accept", "Принимать приглашения автоматически", plan.AutoAccept),
            Txt("По умолчанию приглашение требует вашего решения. Отказ и истечение срока не засчитываются.",
                Muted, 13, wrap: true));
        Card("Подземелья",
            Flag("random", "Случайное из доступных", plan.Random),
            Flag("mine", DungeonPlan.Mine, plan.Mines),
            Flag("fort", DungeonPlan.Keep, plan.Fort),
            Flag("gardens", DungeonPlan.Grove, plan.Gardens));
        Children.Add(Txt("При случайном выборе используется весь тестовый список. В режиме «С группой» " +
            "готова только карта «Янтарные штольни» для бойца. Остальные варианты доступны для ожидания группы.",
            Muted, 13, wrap: true).Space(top: 10));
    }

    // Получаем проверяемую копию настроек очереди из текущих полей.
    private DungeonPlan ReadDungeon() => _profile.Dungeon with
    {
        Role = (DungeonRole)Index("role"), Limit = Number("limit"), AutoAccept = EnabledField("accept"),
        Random = EnabledField("random"), Mines = EnabledField("mine"), Fort = EnabledField("fort"),
        Gardens = EnabledField("gardens")
    };
}
