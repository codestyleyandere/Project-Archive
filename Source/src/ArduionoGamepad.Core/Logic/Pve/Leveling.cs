namespace ArduionoGamepad.Core.Logic.Pve;

// Очередь и текущее занятие используют общую шкалу времени.
// Пока группа выполняет шаг, параллельное занятие приостановлено.
/// <summary>Координация охоты или заданий и похода. Прогресс проверяется повторно после возврата.</summary>
public sealed partial class PveSession
{
    private TimeSpan _work;
    private string? _savedStep, _resumedStep;
    private BagItem? _suspendedItem;
    private int _bagChecks;
    private bool _returnChecked;

    /// <summary>Ожидается решение пользователя из-за расхождения состава сумок.</summary>
    public bool BagDecision { get; private set; }
    /// <summary>Возвращает текущий уровень, опыт, длительности и шаги до и после похода.</summary>
    public LevelSummary LevelResults => new(Profile.Leveling.Job, Book.Level, Book.Xp, Experience, _work,
        _waited, _savedStep, _resumedStep, _bagChecks);
    /// <summary>Подпись текущей задачи для журнала и контрольной точки.</summary>
    public string WorkStep => Profile.UsesQuests ? QuestInstruction :
        $"Фарм · {Profile.Hunt.Zone} · целей {Kills} · кожи {Leather}";

    // Сначала сверяем ранее сохранённый прогресс и доступность места, затем запускаем ожидание.
    private void StartLeveling(QuestProgress? saved)
    {
        if (Profile.UsesQuests)
            StartQuests(saved);
        else
        {
            Book = saved ?? new();
            Book.Check();
            if (Book.Level >= 40)
                Stop("Целевой уровень уже достигнут");
            else
                StartHunt();
        }
        if (!Running || !HasRoom())
            return;
        Register();
        Note("В ожидании группы · " + WorkStep);
    }

    // Чередуем занятие и очередь, учитывая цель уровня и незавершённую обработку.
    private void AdvanceLeveling()
    {
        if (Phase is not (DungeonPhase.Waiting or DungeonPhase.None))
        {
            AdvanceDungeon();
            return;
        }
        if (Book.Level >= 40 && _carcass == null && _salvage.Pending == null)
        {
            Stop("Уровень 40 достигнут · следующего поиска нет");
            return;
        }
        if (Phase == DungeonPhase.Waiting)
        {
            _waited += TimeSpan.FromSeconds(10);
            if (InvitationDue())
            {
                SuspendForGroup();
                return;
            }
        }
        _work += TimeSpan.FromSeconds(10);
        if (Profile.UsesQuests)
            AdvanceQuests();
        else if (_work >= TimeSpan.FromMinutes(Plan.Minutes))
            Stop("Истёк лимит времени фарма");
        else
            AdvanceHunt();
    }

    // Определяем момент учебного приглашения с учётом незаконченных встреч и примеров сумок.
    private bool InvitationDue()
    {
        if (_opponent != null || _questFight || _carcass != null)
            return false;
        // Пользователь может выбрать более строгий фильтр. Ни один предмет
        // не должен попасть в очередь только ради демонстрации.
        if (Profile.Leveling.BagExample)
        {
            if (Profile.Leveling.Example == LevelExample.ChangedBag && _salvage.Next != null)
                return true;
            if (_salvage.Pending != null)
                return true;
            if (_salvage.Next != null)
                return false;
        }
        return Profile.UsesQuests ? Book.Items >= 3 || Book.FirstDone
            : Kills >= 1 || _waited >= TimeSpan.FromSeconds(60);
    }

    // Сохраняем шаг работы и проверяем состояние начатой вещи перед сменой фазы.
    private void SuspendForGroup()
    {
        _savedStep = WorkStep;
        _suspendedItem = _salvage.Next;
        Note("Сохраняю шаг · " + _savedStep);
        if (_salvage.Pending is {} pending)
        {
            if (Profile.Leveling.Example == LevelExample.Uncertain)
            {
                _salvage.Reject("Итог распыления неизвестен");
                Note("Нет подтверждения · обработка вещей приостановлена", JournalKind.Error);
            }
            else
            {
                Note("Приглашение во время распыления · сверяю начатый экземпляр " + pending.Id);
                ConfirmItem(pending, true);
            }
        }
        else if (Profile.Leveling.BagExample && _suspendedItem == null)
            Note("Фильтры не пропустили новую вещь · очередь пуста", JournalKind.Skip);
        if (Running)
            Invite();
    }

    // После похода сверяем уровень, задания и вещи. При конфликте ждём решения вместо продолжения.
    private void ReturnToWork()
    {
        if (!Running || _returnChecked)
            return;
        _returnChecked = true;
        Phase = DungeonPhase.None;
        bool completed = CompletedTrips != 0;
        if (Profile.UsesQuests)
        {
            QuestProgress actual = Book;
            if (completed && Profile.Leveling.Example == LevelExample.HandedIn)
                actual = Book with { FirstDone = true, Selected = Reward.Ask };
            else if (completed && Book.Items == 3)
                actual = Book with { Items = 4 };
            ReconcileQuests(actual);
        }
        RefreshInventory(completed);
        Note($"Сверка после группы · уровень {Book.Level} · свободно мест {FreeSlots}");
        if (Book.Level >= 40 || _finishCurrent)
        {
            Stop(Book.Level >= 40 ? "Уровень 40 достигнут · выход подтверждён, прокачка завершена" :
                "Завершено по команде после текущего подземелья");
            return;
        }
        if (!HasRoom())
            return;
        if (NeedsBagCheck)
        {
            WaitingForPlayer = BagDecision = true;
            Note("Результат вещи неизвестен. Продолжить без распыления или остановить сеанс?");
            return;
        }
        ResumeWork();
    }

    // Моделируем изменение сумок во время отсутствия и заново проверяем кандидатов.
    private void RefreshInventory(bool completed)
    {
        _bagChecks++;
        if (completed)
            FreeSlots = Math.Max(0, FreeSlots - 1);
        if (!Profile.Leveling.Fresh || NeedsBagCheck)
            return;
        var old = BagItem.Sword("Старая вещь", _suspendedItem?.Slot ?? 1, Profile.Character, Guid.Empty);
        var inventory = new List<BagItem>();
        if (_suspendedItem is {} prior && (!completed || Profile.Leveling.Example != LevelExample.ChangedBag))
            inventory.Add(prior);
        else
        {
            inventory.Add(old);
            if (_suspendedItem != null)
                Note($"Ячейка {old.Slot} изменилась · прежняя вещь исключена", JournalKind.Skip);
        }
        inventory.Add(old with { Id = "Чужая", Slot = 400, Owner = null, ReceivedIn = Id });
        inventory.Add(old with { Id = "Защищённая", Slot = 401, Flags = Protection.Locked, ReceivedIn = Id });
        _salvage.Refresh(inventory);
        _suspendedItem = null;
        Note($"Сумки сверены заново · разрешено вещей {_salvage.Remaining}");
    }

    /// <summary>После явного ответа продолжает работу с отключённой обработкой спорной партии.</summary>
    public void ContinueWithoutSalvage()
    {
        if (!Running || !WaitingForPlayer || !BagDecision)
            return;
        WaitingForPlayer = BagDecision = false;
        Note("Новых операций с вещами до конца сеанса не будет");
        ResumeWork();
    }

    // Фиксируем фактический шаг после сверки. Он может отличаться от сохранённого.
    private void ResumeWork()
    {
        _resumedStep = WorkStep;
        Note("Продолжаю актуальный шаг · " + _resumedStep);
    }
}
