namespace ArduionoGamepad.Core.Logic.Pve;

// Учебные задания. После возврата пересчитываем следующий шаг по фактам из журнала персонажа.

/// <summary>Ход заданий по подтверждённым событиям и ответам пользователя.</summary>
public sealed partial class PveSession
{
    /// <summary>Последняя согласованная контрольная точка заданий.</summary>
    public QuestProgress Book { get; private set; } = new();
    /// <summary>Что именно требуется подтвердить. В отсутствие вопроса имеет значение None.</summary>
    public QuestPrompt Question { get; private set; }
    /// <summary>Опыт, полученный в этом запуске, независимо от начального уровня.</summary>
    public int Experience { get; private set; }
    /// <summary>Число сдач, подтверждённых именно в этом сеансе.</summary>
    public int QuestsCompleted { get; private set; }
    /// <summary>Следующая цель с учётом уровня и выбранной истории.</summary>
    public string QuestInstruction => Book.Level >= Profile.Quest.Target ? "Целевой уровень достигнут" :
        Book.Instruction(Profile.Quest.Story);

    private int _emptyDrops;
    private bool _questFight;

    // Восстанавливаем контрольную точку до проверки, осталось ли что-либо выполнить.
    private void StartQuests(QuestProgress? saved)
    {
        var plan = Profile.Quest;
        Book = saved ?? QuestProgress.Initial(plan.Example);
        Book.Check();
        Note($"{plan.Zone} · {plan.Story.Name} · уровень {Book.Level}");
        if (Book.Level >= plan.Target) { Stop("Целевой уровень уже достигнут"); return; }
        var actual = plan.Example switch
        {
            QuestExample.AfterTrip when !Book.FirstDone && Book.Items < 4 => Book with { Items = 4 },
            QuestExample.HandedIn when !Book.FirstDone => Book with { FirstDone = true, Selected = Reward.Ask },
            _ => Book
        };
        ReconcileQuests(actual);
        if (Book.Next == QuestStep.Complete)
            Stop("Цепочка уже пройдена");
    }

    // Принимаем актуальный прогресс даже при снижении количества предметов, не начисляя опыт за старую сдачу.
    internal void ReconcileQuests(QuestProgress actual)
    {
        if (!Running)
            return;
        actual.Check();
        if (!Book.FirstDone && actual.FirstDone)
            Note("Первое задание сдано вручную · повторной сдачи нет");
        if (actual.Items != Book.Items)
            Note($"Сверка · сохранено {Book.Items}/5, сейчас {actual.Items}/5, осталось {actual.Needed}");
        Book = actual;
        _questFight = false;
        Note("Текущий шаг · " + QuestInstruction);
    }

    // Завершаем события добычи и только затем двигаемся по вычисленному шагу истории.
    private void AdvanceQuests()
    {
        var plan = Profile.Quest;
        var story = plan.Story;
        if (Book.Level >= plan.Target) { Stop("Целевой уровень достигнут"); return; }
        if (_carcass is { } body)
        {
            if (HasRoom()) Harvest(body);
            return;
        }
        if (_salvage.Remaining > 0)
        {
            AdvanceBags();
            return;
        }
        switch (Book.Next)
        {
            case QuestStep.TakeFirst:
                Book = Book with { FirstAccepted = true };
                Note($"Принято «{story.First}» · {story.Giver}");
                break;
            case QuestStep.TakeSecond:
                Book = Book with { SecondAccepted = true };
                Note($"Принято «{story.Second}» · общая цель в зоне {plan.Zone}");
                break;
            case QuestStep.Hunt:
                if (!_questFight)
                {
                    _questFight = Review(new("Волк", false));
                    return;
                }
                _questFight = false;
                string id = $"wolf-{Book.Wolves}-{Book.OtherWolfCredit}";
                CreditWolf(id, !Book.FirstDone, !Book.SecondDone);
                if (plan.Skin || Profile.Salvage.Mode == SalvageMode.Fresh)
                    _carcass = new Creature("quest-" + id, "Волк", plan.Zone, Distance: 1);
                break;
            case QuestStep.Gather:
                if (!HasRoom()) return;
                if (plan.Example == QuestExample.NoDrop)
                {
                    Note($"Предмет не выпал · попытка {++_emptyDrops}/{plan.Attempts}", JournalKind.Empty);
                    if (_emptyDrops >= plan.Attempts)
                        Ask(QuestPrompt.NeedItem, $"Нужен игрок · найдите «{story.Token}» и подтвердите получение.");
                    return;
                }
                string token = $"item-{Book.Items + 1}";
                CreditItem(token);
                if (plan.Example == QuestExample.Duplicate)
                    CreditItem(token);
                break;
            case QuestStep.Object:
                if (plan.Example == QuestExample.Unknown)
                {
                    Ask(QuestPrompt.Mechanic, $"Нужен игрок · неизвестная механика «{story.Object}». Подтвердите активацию вручную.");
                    return;
                }
                Book = Book with { Activated = true };
                Note("Объект активирован · " + story.Object, JournalKind.Success);
                break;
            case QuestStep.Talk:
                Book = Book with { Talked = true };
                Note("Разговор завершён · " + story.Contact, JournalKind.Success);
                break;
            case QuestStep.Reward:
                if (plan.Preference == Reward.Ask)
                    Ask(QuestPrompt.ChooseReward, "Выберите награду за выполненное задание.");
                else
                    PickReward(plan.Preference);
                break;
            case QuestStep.TurnIn:
                bool second = Book.FirstDone;
                CompleteQuest(second);
                if (plan.Example == QuestExample.Duplicate)
                    CompleteQuest(second);
                break;
            case QuestStep.Complete:
                Stop("Цепочка пройдена · автоматического выбора следующей зоны нет");
                break;
        }
    }

    // Для двух целей проверяем зачёт отдельно. Сама победа учитывается один раз.
    internal void CreditWolf(string id, bool firstObjective, bool secondObjective)
    {
        if (!Running || WaitingForPlayer || Book.Next != QuestStep.Hunt)
            return;
        bool a = firstObjective && Book.FirstAccepted && !Book.FirstDone && Book.Wolves < 2 && First("quest-a", id);
        bool b = secondObjective && Book.SecondAccepted && !Book.SecondDone && !Book.OtherWolfCredit && First("quest-b", id);
        if (!a && !b)
            return;
        Book = Book with { Wolves = Book.Wolves + (a ? 1 : 0), OtherWolfCredit = Book.OtherWolfCredit || b };
        if (First("quest-kill", id))
        {
            Kills++;
            _bySpecies["Волк"] = Kills;
        }
        Note($"Волк · первое задание {Book.Wolves}/2 · второе {(Book.OtherWolfCredit ? 1 : 0)}/1", JournalKind.Success);
    }

    // Проверяем идентификатор перед увеличением числа предметов задания.
    internal void CreditItem(string id)
    {
        if (WaitingForPlayer || Book.Next != QuestStep.Gather || !First("quest-item", id))
            return;
        Book = Book with { Items = Book.Items + 1 };
        Note($"{Profile.Quest.Story.Token} · {Book.Items}/5", JournalKind.Success);
    }

    // Сохраняем вопрос и приостанавливаем автоматические шаги до ответа.
    private void Ask(QuestPrompt prompt, string text)
    {
        Question = prompt;
        WaitingForPlayer = true;
        Note(text);
    }

    /// <summary>Применяет ответ только к ожидающему вопросу и возвращает управление сценарию.</summary>
    public void AnswerQuest(Reward choice = Reward.Ask)
    {
        if (!Running || !WaitingForPlayer || Question == QuestPrompt.None ||
            Question == QuestPrompt.ChooseReward && choice is not (Reward.Weapon or Reward.Armor))
            return;
        var question = Question;
        Question = QuestPrompt.None;
        WaitingForPlayer = false;
        switch (question)
        {
            case QuestPrompt.ChooseReward:
                PickReward(choice);
                break;
            case QuestPrompt.Mechanic:
                Book = Book with { Activated = true };
                Note("Активацию подтвердил игрок");
                break;
            case QuestPrompt.NeedItem:
                CreditItem("manual-" + Book.Items);
                _emptyDrops = 0;
                break;
        }
    }

    // Фиксируем выбранную награду отдельно от сдачи задания.
    private void PickReward(Reward choice)
    {
        Book = Book with { Selected = choice };
        Note(choice == Reward.Weapon ? "Награда · оружие" : "Награда · броня");
    }

    // Проверяем повтор события сдачи перед начислением опыта и переходом к следующей части.
    internal void CompleteQuest(bool second)
    {
        if (!Running || WaitingForPlayer || Book.Next != QuestStep.TurnIn || second != Book.FirstDone || Book.SecondDone ||
            !First("turn-in", second ? "second" : "first"))
            return;
        int earned = second ? QuestPlan.SecondXp : QuestPlan.FirstXp;
        var story = Profile.Quest.Story;
        var name = second ? story.Second : story.First;
        Book = Book with { FirstDone = true, SecondDone = second, Selected = Reward.Ask };
        QuestsCompleted++;
        Note($"Сдано «{name}» · {story.Giver} · награда сохранена", JournalKind.Success);
        GainExperience("quest-" + name, earned);
        if (Book.Level >= Profile.Quest.Target)
            Stop("Целевой уровень достигнут · новый маршрут не начат");
        else if (Book.Next == QuestStep.Complete)
            Stop("Цепочка пройдена · выберите другую цепочку вручную");
    }

    // Пересчитываем уровень и остаток при переходе через порог опыта.
    private void GainExperience(string receipt, int amount)
    {
        if (!First("xp", receipt))
            return;
        int total = Book.Xp + amount;
        Book = Book with { Level = Book.Level + total / QuestPlan.PerLevel, Xp = total % QuestPlan.PerLevel };
        Experience += amount;
        Note($"+{amount} опыта · уровень {Book.Level} · {Book.Xp}/1000", JournalKind.Success);
    }
}
