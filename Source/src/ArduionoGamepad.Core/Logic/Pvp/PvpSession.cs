using System.Collections.Immutable;

namespace ArduionoGamepad.Core.Logic.Pvp;

/// <summary>Одна тренировка. Только события упражнения продвигают время и подтверждают итог матча.</summary>
public sealed class PvpSession
{
    private readonly SessionJournal _journal = new();
    private readonly Func<PvpExampleState, string?>? _preview;
    private readonly List<MatchOutcome> _outcomes = [];
    private readonly DateTimeOffset _started = DateTimeOffset.Now;
    private readonly Guid _id = Guid.NewGuid();
    private int _turn = -1, _number = 1, _roundDeaths;
    private bool _interruptionShown, _resultSeen;
    private TimeSpan _roundStart;
    private MatchTicket? _selected;
    // Для текущего раунда берём карту принятого приглашения, не изменяя исходное правило серии.
    private PvpProfile RoundProfile => _selected == null ? Profile : Profile with { Map = _selected.Map };

    /// <summary>Проверенные настройки этой серии.</summary>
    public PvpProfile Profile { get; }
    /// <summary>Текущая фаза матча или ожидания.</summary>
    public PvpPhase Phase { get; private set; }
    /// <summary>Общее состояние журнала работы и пауз.</summary>
    public SessionState State => _journal.State;
    /// <summary>Признак активного сеанса. Для автоматического шага учитывается также Waiting.</summary>
    public bool Running => State == SessionState.Running;
    /// <summary>Время работы без пауз.</summary>
    public TimeSpan Active => _journal.Active;
    /// <summary>События очередей и матчей в хронологическом порядке.</summary>
    public IReadOnlyList<JournalEntry> Log => _journal.Entries;
    /// <summary>Итоги уже подтверждённых матчей серии.</summary>
    public IReadOnlyList<MatchOutcome> Results => _outcomes.AsReadOnly();
    /// <summary>Фиксируется при первой остановке вместе с её причиной.</summary>
    public PvpReport? Report { get; private set; }
    /// <summary>Количество матчей с подтверждённым результатом.</summary>
    public int Completed => _outcomes.Count;
    /// <summary>Победы среди завершённых матчей.</summary>
    public int Wins { get; private set; }
    /// <summary>Сумма только подтверждённых наград.</summary>
    public int Honor { get; private set; }
    /// <summary>Учебные случаи гибели участника.</summary>
    public int Deaths { get; private set; }
    /// <summary>Приглашения, срок которых уже истёк.</summary>
    public int ExpiredInvites { get; private set; }
    /// <summary>Число прерываний, зафиксированных в серии.</summary>
    public int Interrupted { get; private set; }
    /// <summary>Зарегистрированные заявки. На один матч может приходиться несколько.</summary>
    public int Registrations { get; private set; }
    /// <summary>Заявки, отозванные до начала следующего этапа.</summary>
    public int Withdrawn { get; private set; }
    /// <summary>Неизменяемый список ожидающих предложений.</summary>
    public ImmutableArray<MatchTicket> Pending { get; private set; } = [];
    /// <summary>Общее время ожидания в учебной очереди.</summary>
    public TimeSpan QueueTime { get; private set; }
    /// <summary>Длительность матча по шкале сценария без очереди.</summary>
    public TimeSpan BattleTime { get; private set; }
    /// <summary>Последнее подтверждённое состояние команд. При потере данных скрывается.</summary>
    public MatchFrame? Frame { get; private set; }
    /// <summary>Выбор тактики для объяснения очередного эпизода.</summary>
    public Approach Route { get; private set; }
    /// <summary>Явно выбранный участник. Пустое значение возвращает выбор сценарию.</summary>
    public string? Focus { get; private set; }
    /// <summary>Сколько соперников выбрало каждого участника. При отсутствии кадра счётчики недоступны.</summary>
    public TeamFocus? Selections => Frame == null ? null : TeamFocus.Count(Frame, Focus);
    /// <summary>Участник, к которому относится последнее объяснение.</summary>
    public string? Target { get; private set; }
    /// <summary>Название предложенной способности. Отсутствует, если нет допустимого совета.</summary>
    public string? Suggestion { get; private set; }
    /// <summary>Пояснение к подсказке или причине её отсутствия.</summary>
    public string Detail { get; private set; } = "";
    /// <summary>Короткое сообщение о последнем переходе для окна.</summary>
    public string Current { get; private set; } = "";
    /// <summary>После текущего матча новый поиск не начнётся.</summary>
    public bool AfterMatch { get; private set; }
    /// <summary>Обычное продолжение недоступно до повторного подтверждения данных примера.</summary>
    public bool NeedsRefresh { get; private set; }
    /// <summary>Отличает фазы матча от регистрации, приглашения и завершённого сеанса.</summary>
    public bool InMatch => Phase is PvpPhase.Preparation or PvpPhase.Round or PvpPhase.Fallen or PvpPhase.Result or PvpPhase.Exit;
    /// <summary>Доступность ручной цели и тактики при наличии текущего кадра.</summary>
    public bool CanChoose => Running && Phase == PvpPhase.Round && Frame != null;
    /// <summary>Приглашение и пошаговый помощник требуют решения пользователя вместо автоматического шага.</summary>
    public bool Waiting => Running && (Phase == PvpPhase.Invitation ||
        Profile.Mode == PvpMode.Coach && Phase == PvpPhase.Round);
    /// <summary>Подпись выбранной карты либо ожидающих заявок для окна.</summary>
    public string Field => _selected?.Name ?? (Phase == PvpPhase.Queue && Pending.Length > 1
        ? "Две очереди · флаги и базы" : Pending.Length == 1 ? Pending[0].Name :
            Profile.MapTitle(Completed + (_resultSeen ? 0 : 1)));
    /// <summary>Счёт из подтверждённого результата или текущего эпизода. Прочерк означает отсутствие данных.</summary>
    public string Score => _resultSeen && Completed > 0 ? _outcomes[^1].Score : Frame?.Score ?? "—";

    /// <summary>Проверяет параметры и выбирает исходную фазу. Подсказка ротации подключается по желанию.</summary>
    public PvpSession(PvpProfile profile, Func<PvpExampleState, string?>? preview = null)
    {
        profile.Check();
        Profile = profile;
        _preview = preview;
        Note($"Демо · {profile.Character} / {profile.Spec} · {profile.RoleName}");
        if (profile.Mode == PvpMode.Coach)
            Prepare();
        else if (profile.Scenario == MatchExample.Lockout)
            Enter(PvpPhase.Lockout, "Регистрация пока недоступна · осталось 30 с");
        else
            Register();
    }

    /// <summary>Приостанавливает учебный ход и убирает утративший актуальность совет.</summary>
    public void Pause()
    {
        if (!Running) return;
        ClearHint();
        _journal.Pause(Active);
    }

    /// <summary>Продолжает только при наличии проверенного состояния примера.</summary>
    public void Resume()
    {
        if (State != SessionState.Paused || NeedsRefresh) return;
        _journal.Resume(_journal.Elapsed);
        if (Phase == PvpPhase.Round) Explain();
    }

    /// <summary>Разрешает возобновление после потери данных или неизвестной карты.</summary>
    public void RefreshExample()
    {
        if (State != SessionState.Paused || !NeedsRefresh) return;
        NeedsRefresh = false;
        Current = "Тестовые данные восстановлены. Нажмите «Продолжить».";
    }

    /// <summary>Закрывает очередь и подсказки. Возвращает единственный итог серии.</summary>
    public void Stop(string why = "Остановлено пользователем")
    {
        if (Report != null) return;
        WithdrawPending();
        var summary = _journal.Stop(_journal.Elapsed, why);
        Current = why;
        Phase = PvpPhase.Ended;
        NeedsRefresh = false;
        ClearBoard();
        Report = new(_id, _started, Profile, summary, [.. _outcomes], QueueTime, BattleTime,
            Deaths, ExpiredInvites, Wins, Honor, Interrupted, Registrations, Withdrawn);
    }

    /// <summary>Запоминает просьбу завершить серию после текущего матча.</summary>
    public void FinishCurrent()
    {
        if (!Running || AfterMatch) return;
        if (!InMatch) { Stop("Поиск остановлен до начала матча"); return; }
        AfterMatch = true;
        Note("После матча новой регистрации не будет");
    }

    /// <summary>Обрабатывает решение по текущему учебному приглашению.</summary>
    public void Answer(bool accept)
    {
        if (!Running || Phase != PvpPhase.Invitation) return;
        if (accept) Prepare();
        else Stop("Приглашение отклонено · матч не засчитан");
    }

    /// <summary>Устанавливает или снимает ручную цель и заново проверяет подсказку.</summary>
    public void ChooseFocus(string? name)
    {
        if (!CanChoose) return;
        if (name != null && !Frame!.Enemies.Concat(Frame.Allies.Skip(1)).Any(x => x.Name == name))
            throw new InvalidDataException("Этой цели нет в составе матча.");
        Focus = name;
        Explain();
        Note(name == null ? "Цель снова выбирается по сценарию" : $"Своя цель · {name} · {Detail}");
    }

    /// <summary>Изменяет приоритет команды в открытом эпизоде без перехода к следующему кадру.</summary>
    public void ChooseRoute(Approach route)
    {
        if (!CanChoose || Profile.Mode != PvpMode.Coach) return;
        if (!Enum.IsDefined(route)) throw new InvalidDataException("Неизвестная тактика.");
        Route = route;
        Explain();
        Note($"Смена тактики · {Current}");
    }

    /// <summary>Продвигает одну фазу. Переход к новому матчу учитывает оба предела серии.</summary>
    public void Step()
    {
        if (!Running || Phase == PvpPhase.Invitation) return;
        var elapsed = TimeSpan.FromSeconds(Phase == PvpPhase.Lockout ? 30 : 10);
        _journal.Advance(_journal.Elapsed + elapsed);
        if (Phase == PvpPhase.Queue) QueueTime += elapsed;
        if (Phase is PvpPhase.Round or PvpPhase.Fallen) BattleTime += elapsed;
        switch (Phase)
        {
            case PvpPhase.Lockout:
                Note("Ограничение регистрации снято");
                Register();
                break;
            case PvpPhase.Queue:
                AdvanceQueues((int)elapsed.TotalSeconds);
                break;
            case PvpPhase.Preparation:
                if (Profile.Scenario == MatchExample.UnknownMap && !_interruptionShown)
                {
                    Hold("Карта неизвестна · дождитесь подтверждённого примера");
                    break;
                }
                _roundStart = BattleTime;
                NextFrame();
                break;
            case PvpPhase.Fallen:
                Note("Воскрешение подтверждено", JournalKind.Success);
                NextFrame();
                break;
            case PvpPhase.Round:
                if (_turn == 1 && !_interruptionShown)
                {
                    if (Profile.Scenario == MatchExample.LostState)
                    {
                        Hold("Состояние матча потеряно · подсказка снята");
                        break;
                    }
                    if (Profile.Scenario == MatchExample.Interrupted)
                    {
                        _interruptionShown = true;
                        Interrupted++;
                        ClearBoard();
                        Enter(PvpPhase.Exit, "Матч прерван · нет подтверждённого итога", JournalKind.Skip);
                        break;
                    }
                }
                NextFrame();
                break;
            case PvpPhase.Result:
                Confirm(_outcomes[^1]);
                Enter(PvpPhase.Exit, "Выход из матча · проверка лимитов");
                break;
            case PvpPhase.Exit:
                if (AfterMatch) Stop("Остановлено после матча");
                else if (Completed >= Profile.Matches) Stop("Лимит матчей достигнут");
                else if (Profile.HonorLimit > 0 && Honor >= Profile.HonorLimit) Stop("Цель по чести достигнута");
                else Register();
                break;
        }
    }

    /// <summary>Останавливает ускоренный просмотр при первом вопросе, завершении или защитном пределе.</summary>
    public void ToDecision()
    {
        // Ограничиваем число переходов на случай зацикливания нового примера.
        for (int i = 0; i < 300 && Running; i++)
        {
            Step();
            if (Waiting || !Running) return;
        }
        if (Running) Stop("Остановлено из-за предела шагов примера");
    }

    // Готовим одну или две заявки с учётом текущего правила выбора полей.
    private void Register()
    {
        _resultSeen = false;
        _selected = null;
        ClearBoard();
        MatchTicket Ticket(BattleMap map, int seconds) =>
            new(++Registrations, map, (Profile with { Map = map }).MapTitle(Completed + 1), seconds);
        // Оба примера используют одну шкалу времени. В каждой третьей паре заявки завершаются одновременно.
        Pending = Profile.DualQueue
            ? [Ticket(BattleMap.Flags, Completed % 3 == 0 ? 20 : 10),
               Ticket(BattleMap.Bases, Completed % 3 == 1 ? 20 : 10)]
            : [Ticket(Profile.MapAt(Completed + 1), 10)];
        Enter(PvpPhase.Queue, Pending.Length == 2 ? "Ждём первое приглашение" : $"Ожидание матча · {Field}");
    }

    // Проверяем время до приглашения и выбираем доступное предложение.
    private void AdvanceQueues(int seconds)
    {
        Pending = [.. Pending.Select(t => t with { RemainingSeconds = Math.Max(0, t.RemainingSeconds - seconds) })];
        var ready = Pending.FirstOrDefault(t => t.RemainingSeconds == 0);
        if (ready == null) return;
        Pending = Pending.Remove(ready);
        if (Profile.Scenario == MatchExample.Expiry && ExpiredInvites == 0)
        {
            ExpiredInvites++;
            Note($"Срок приглашения истёк · {ready.Name} · лимит сохранён", JournalKind.Skip);
            if (Pending.IsEmpty) Register();
            else Enter(PvpPhase.Queue, $"Ожидание второй очереди · {Pending[0].Name}");
            return;
        }
        _selected = ready;
        _number = ready.Id;
        Enter(PvpPhase.Invitation, $"Приглашение · {Field}");
        if (Profile.AutoAccept) Answer(true);
    }

    // При выборе предложения или выходе учитываем оставшиеся неиспользованные заявки.
    private void WithdrawPending()
    {
        if (Pending.IsEmpty) return;
        Withdrawn += Pending.Length;
        if (Running) Note("Заявки сняты · " + string.Join(", ", Pending.Select(t => t.Name)));
        Pending = [];
    }

    // Подготавливаем следующий раунд без сохранения цели из старого матча.
    private void Prepare()
    {
        WithdrawPending();
        _turn = -1;
        _roundDeaths = 0;
        Enter(PvpPhase.Preparation, $"Подготовка к старту · {Field}");
    }

    // При потере данных скрываем устаревшие сведения и требуем обновить пример.
    private void Hold(string reason)
    {
        _interruptionShown = NeedsRefresh = true;
        // Временная потеря кадра убирает подсказку и счётчики. Ручной выбор проверим
        // заново только при получении следующего события того же упражнения.
        ClearHint();
        Frame = null;
        Current = reason;
        _journal.Pause(_journal.Elapsed, reason);
    }

    // Обрабатываем очередной учебный эпизод или фиксируем результат последнего.
    private void NextFrame()
    {
        _turn++;
        if (_turn == MatchExamples.Turns(Profile))
        {
            bool win = Completed % 2 == 0;
            bool arena = Profile.Mode == PvpMode.Arena;
            bool flags = RoundProfile.MapAt(Completed + 1) == BattleMap.Flags;
            string score = arena ? (win ? "1 : 0" : "0 : 1") :
                flags ? (win ? "2 : 1" : "1 : 2") : (win ? "500 : 440" : "440 : 500");
            int? reward = arena ? 0 : Profile.Scenario == MatchExample.NoReward && Completed == 0 ? null : win ? 120 : 60;
            Confirm(new(_number, Field, score, win, reward, _roundDeaths, BattleTime - _roundStart));
            return;
        }
        Frame = MatchExamples.Frame(RoundProfile, Completed + 1, _turn);
        if (Frame.Allies[0].Health == 0)
        {
            Deaths++;
            _roundDeaths++;
            Focus = null;
            ClearHint();
            Enter(PvpPhase.Fallen, Frame.Task);
            return;
        }
        Phase = PvpPhase.Round;
        Explain();
        Note(Current + " · " + Detail);
    }

    // Поясняем выбор участника и учитываем ограничения до вызова ротации.
    private void Explain()
    {
        ClearHint();
        if (Frame is not { } frame) return;
        var player = frame.Allies[0];
        Current = frame.Task;
        if (player.Controlled)
        {
            Detail = "Контроль на персонаже · подсказка приостановлена";
            return;
        }
        if (Route == Approach.Group)
            Current = "Держаться своей группы";
        else if (Route == Approach.Defense)
            Current = RoundProfile.MapAt(Completed + 1) == BattleMap.Flags ? "Охранять свою базу" : "Защищать ближайшую точку";

        var team = frame.Allies.Skip(1);
        var partner = team.OrderBy(member => member.Health).First();
        var designated = team.FirstOrDefault(a => a.Name == frame.Carrier);
        var opponent = frame.Enemies.First(x => x.Name == frame.Mark);
        var target = Focus != null ? frame.Enemies.Concat(team).FirstOrDefault(x => x.Name == Focus) :
            Profile.Role switch
            {
                PvpRole.Healer => partner.Health < 50 ? partner : designated ?? partner,
                _ when Route == Approach.Group => opponent,
                _ when Route == Approach.Defense => frame.Enemies.OrderBy(enemy => enemy.Distance).First(),
                PvpRole.Guard => frame.Enemies[0],
                _ => opponent
            };
        if (target == null || target.Health <= 0)
        {
            Focus = null;
            Detail = "Выбранная цель недоступна · выберите другую";
            return;
        }
        Target = target.Name;
        bool friendly = team.Contains(target);
        if (!friendly && target.Controlled) { Detail = "Цель под контролем · не сбивать"; return; }
        if (target.Distance > 40) { Detail = "Цель вне дальности учебного примера"; return; }
        string why = Focus != null ? "Ваша цель" : Profile.Role switch
        {
            PvpRole.Healer => "Помощь союзнику",
            _ when Route == Approach.Defense => "Ближайший противник",
            _ when Route == Approach.Group => "Общая цель группы",
            PvpRole.Guard => "Прикрытие от бойца", _ => "Метка отряда"
        };
        Suggestion = _preview?.Invoke(new(player, target, friendly ? target : partner,
            friendly, frame.Enemies.Count(e => e.Health > 0 && e.Distance <= 40), frame.UnderAttack));
        Detail = $"{why} · {Target} · " + (Suggestion ?? "нет подходящего правила");
    }

    // Повторный итог не увеличивает победы и награду второй раз.
    private void Confirm(MatchOutcome result)
    {
        if (_resultSeen || result.Number != _number)
        {
            Note("Повтор итога пропущен · награда уже учтена или неизвестна", JournalKind.Skip);
            return;
        }
        _outcomes.Add(result);
        _resultSeen = true;
        if (result.Won) Wins++;
        Honor += result.Honor ?? 0;
        ClearBoard();
        string reward = result.Honor is int points ? $"честь +{points}" : "честь не подтверждена";
        Enter(PvpPhase.Result, $"{(result.Won ? "Победа" : "Поражение")} · {result.Score} · {reward}", JournalKind.Success);
    }

    // Снимаем подсказку, не уничтожая составы команд.
    private void ClearHint()
    {
        Target = Suggestion = null;
        Detail = "";
    }

    // Сбрасываем сведения кадра и ручную цель, чтобы старые данные не попали в новую фазу.
    private void ClearBoard()
    {
        ClearHint();
        Frame = null;
        Focus = null;
    }

    // Синхронизируем смену фазы с поясняющей записью журнала.
    private void Enter(PvpPhase phase, string text, JournalKind kind = JournalKind.Notice)
    {
        Phase = phase;
        Current = text;
        Note(text, kind);
    }

    // Обновляем строку состояния и историю согласованно.
    private void Note(string text, JournalKind kind = JournalKind.Notice) => _journal.Add(kind, text);
}
