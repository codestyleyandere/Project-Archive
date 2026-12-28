namespace ArduionoGamepad.Core.Logic.Pve;

/// <summary>
/// Регистрация и ожидание приглашений учебного подземелья. Для маршрута без очереди используется
/// RouteSession.
/// </summary>
public sealed partial class PveSession
{
    // Все параметры очереди берём из снимка настроек этого запуска.
    private DungeonPlan QueuePlan => Profile.Dungeon;
    // У отдельной очереди и примера группового похода разные наборы событий.
    private DungeonExample QueueExample => Profile.Mode == PveMode.Queue ? QueuePlan.QueueExample : QueuePlan.RouteExample;
    private int _registrations, _expired, _rejected, _interrupted;
    private bool _finishCurrent;
    // Постоянное начальное значение позволяет повторить пример со случайным выбором карты.
    private readonly Random _mapDraw = new(42);
    private TimeSpan _waited, _inside;

    /// <summary>Текущая фаза от регистрации до выхода и перерыва.</summary>
    public DungeonPhase Phase { get; private set; }
    /// <summary>Засчитанные походы. Отказ и прерывание не дают прохождения.</summary>
    public int CompletedTrips { get; private set; }
    /// <summary>Название предложенной или последней доступной карты.</summary>
    public string? CurrentMap { get; private set; }
    /// <summary>Снимок счётчиков ожидания, похода и решения об остановке серии.</summary>
    public DungeonSummary DungeonResults => new(_registrations, CompletedTrips, _expired, _rejected, _interrupted,
        _waited, _inside, CurrentMap, _finishCurrent);
    /// <summary>Подпись фазы для текущего шага в окне.</summary>
    public string PhaseName => Phase switch
    {
        DungeonPhase.Waiting => "Поиск группы", DungeonPhase.Invitation => "Приглашение",
        DungeonPhase.Loading => "Загрузка", DungeonPhase.Manual => "Ручное прохождение",
        DungeonPhase.Regroup => "Жду группу", DungeonPhase.Following => "Иду с группой",
        DungeonPhase.Fight => "Общая цель", DungeonPhase.Dead => "Гибель",
        DungeonPhase.Return => "Возвращение", DungeonPhase.Mechanic => "Жду игрока",
        DungeonPhase.Boss => "Бой с боссом", DungeonPhase.Exit => "Выход",
        DungeonPhase.Cooldown => "Ограничение поиска", _ => "Вне очереди"
    };

    // Исключаем повторную регистрацию и проверяем применимость выбранной роли.
    internal bool Register()
    {
        if (!Profile.UsesQueue || !Running || Phase != DungeonPhase.None || CompletedTrips >= QueuePlan.Limit ||
            Profile.Combined && _registrations != 0)
            return false;
        if (QueueExample == DungeonExample.RoleUnavailable)
        {
            Stop("Выбранная роль сейчас недоступна");
            return false;
        }
        if (Profile.Mode == PveMode.Dungeon && QueuePlan.Role != DungeonRole.Fighter)
        {
            Stop("С группой доступен только боец. Для другой роли выберите «Только очередь».");
            return false;
        }
        _registrations++;
        Phase = DungeonPhase.Waiting;
        Note($"Регистрация №{_registrations} · {QueuePlan.RoleName} · поиск группы");
        return true;
    }

    /// <summary>Отключает дальнейший подбор, сохраняя текущую задачу до её окончания.</summary>
    public void FinishAfterCurrent()
    {
        if (!Running || !Profile.UsesQueue || _finishCurrent)
            return;
        _finishCurrent = true;
        Note("Завершу после текущего подземелья · следующий поиск выключен");
    }

    // Выбираем предложение по примеру. При ручном принятии таймер ждёт пользователя.
    private void Invite()
    {
        if (!Running || Phase != DungeonPhase.Waiting)
            return;
        var maps = QueuePlan.Maps;
        CurrentMap = QueueExample == DungeonExample.OtherMap ? DungeonPlan.Keep
            : maps[QueuePlan.Random ? _mapDraw.Next(maps.Length) : (_registrations - 1) % maps.Length];
        Phase = DungeonPhase.Invitation;
        Note("Приглашение · " + CurrentMap);
        if (_registrations == 1 && QueueExample is DungeonExample.Series or DungeonExample.Expired)
        {
            AnswerInvite(false, expired: true);
            return;
        }
        if (!QueuePlan.AutoAccept)
        {
            WaitingForPlayer = true;
            Note("Найдена группа · подтвердите приглашение в «" + CurrentMap + "»");
        }
    }

    /// <summary>Учитывает принятие, отказ и истечение срока только в фазе приглашения.</summary>
    public void AnswerInvite(bool accept, bool expired = false)
    {
        if (!Running || Phase != DungeonPhase.Invitation)
            return;
        WaitingForPlayer = false;
        if (expired || !accept)
        {
            if (expired) _expired++;
            else _rejected++;
            Note(expired ? "Срок приглашения истёк" : "Приглашение отклонено", JournalKind.Skip);
            NextRegistration();
            return;
        }
        Phase = DungeonPhase.Loading;
        Note(QueuePlan.AutoAccept ? "Принято по правилу · загрузка" : "Приглашение принято · загрузка");
    }

    // Проверяем поддержку карты. Для режима одной очереди дальнейший этап остаётся ручным.
    private void EnterMap()
    {
        if (_registrations == 1 && QueueExample == DungeonExample.GroupRejected)
        {
            _rejected++;
            Note("Группа распалась до входа · без зачёта", JournalKind.Skip);
            NextRegistration();
            return;
        }
        if (Profile.Mode == PveMode.Queue)
        {
            Phase = DungeonPhase.Manual;
            Note("Внутри управляет игрок · ожидаю подтверждённого итога");
            return;
        }
        if (CurrentMap != DungeonPlan.Mine)
        {
            Stop($"«{CurrentMap}» · маршрут не поддерживается. Дальше нужен игрок.");
            return;
        }
        Phase = DungeonPhase.Regroup;
        Note($"Вход · {CurrentMap} · жду готовности группы");
    }

    // Событие прерывания относится к конкретной попытке серии.
    private bool TripInterrupted => QueueExample == DungeonExample.Series && _registrations == 3 ||
        QueueExample == DungeonExample.Interrupted && _registrations == 1;

    // Различаем успешное завершение и прерывание. Повторные результаты не дают второе прохождение.
    internal void TripResult(int registration, bool completed)
    {
        if (!Running || registration != _registrations || Phase is not (DungeonPhase.Manual or DungeonPhase.Boss) ||
            !First("dungeon", registration.ToString()))
            return;
        if (completed)
        {
            CompletedTrips++;
            if (Profile.Combined)
                GainExperience($"dungeon-{registration}", Profile.Leveling.Example == LevelExample.ReachLevel
                    ? 1000 - Book.Xp : 400);
            Note($"Итог похода №{registration} подтверждён · {CompletedTrips}/{QueuePlan.Limit}", JournalKind.Success);
        }
        else
        {
            _interrupted++;
            Note($"Поход №{registration} прерван · без зачёта", JournalKind.Skip);
        }
        Phase = DungeonPhase.Exit;
    }

    // Перед повторным поиском учитываем лимит, завершение серии и возвращение к прокачке.
    private void NextRegistration()
    {
        if (Profile.Combined)
        {
            ReturnToWork();
            return;
        }
        if (_finishCurrent || CompletedTrips >= QueuePlan.Limit)
        {
            Stop(_finishCurrent ? "Завершено по команде после текущего подземелья" : "Лимит прохождений достигнут");
            return;
        }
        Phase = DungeonPhase.Cooldown;
        Note("Ожидаю разрешения на новый поиск");
    }

    // Передаём шаг обработчику текущей фазы. Время ожидания и нахождения внутри считается раздельно.
    private void AdvanceDungeon()
    {
        if (Phase is DungeonPhase.Waiting or DungeonPhase.Invitation)
            _waited += TimeSpan.FromSeconds(10);
        else if (Phase is not (DungeonPhase.None or DungeonPhase.Cooldown or DungeonPhase.Loading))
            _inside += TimeSpan.FromSeconds(10);

        switch (Phase)
        {
            case DungeonPhase.Waiting:
                Invite();
                break;
            case DungeonPhase.Invitation:
                AnswerInvite(true);
                break;
            case DungeonPhase.Loading:
                EnterMap();
                break;
            case DungeonPhase.Cooldown:
                if (QueueExample == DungeonExample.Restricted && First("delay", _registrations.ToString()))
                {
                    Note("Повторная регистрация временно недоступна");
                    break;
                }
                Phase = DungeonPhase.None;
                Register();
                break;
            case DungeonPhase.Manual:
            case DungeonPhase.Boss:
                TripResult(_registrations, !TripInterrupted);
                if (QueueExample == DungeonExample.Series)
                    TripResult(2, true);
                break;
            case DungeonPhase.Exit:
                Note("Выход из подземелья · " + CurrentMap);
                NextRegistration();
                break;
            default:
                AdvanceMap();
                break;
        }
    }
}
