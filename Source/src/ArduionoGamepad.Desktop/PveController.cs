using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Logic.Pve;
using System.Windows.Threading;

namespace ArduionoGamepad.Desktop;

// Жизненный цикл учебного сеанса PvE. Здесь окно передаёт движку пример и сохраняет результаты.

internal sealed partial class Dashboard
{
    private readonly PveStore _pveStore;
    private readonly DispatcherTimer _pveClock = new() { Interval = TimeSpan.FromSeconds(1) };
    private PveSession? _session;
    // Итог другого занятия не должен появляться в счётчиках открытой страницы.
    private PveSession? _trial
    {
        get => _session != null && (PveActive || _session.Profile.Mode == Plan.Mode) ? _session : null;
        set => _session = value;
    }
    private PveProfile? _pveProfile;
    private string? _pveError, _pveLoadError, _reportPath;
    private PveForm? _pveForm;
    private BagReview? _review;
    // Запоминаем предпросмотр до изменения параметров, чтобы не потерять выбор отдельных вещей.
    private BagReview Bag => _review ??= new BagReview(Plan);
    // Пауза сохраняет за сеансом право на управление даже с соседней вкладки.
    private bool PveActive => _session != null && _session.State != SessionState.Stopped;

    // При переходе к профессии не затираем последний боевой режим. В старых файлах
    // Skin и Disenchant остаются допустимы и читаются без перезаписи настроек.
    private PveProfile Plan
    {
        get
        {
            var stored = StoredPlan;
            var mode = PveActive ? _session!.Profile.Mode : _pveForm?.Mode ?? (InCraft ? SelectedCraft : stored.Mode);
            // Выключенный режим не выбираем автоматически и не перезаписываем в профиле.
            if (!IsCraft(mode) && !Enabled(CombatKey(mode)) && Available(Section.Pve))
                mode = ModuleCatalog.Combat.First(item => Enabled(CombatKey(item.Mode))).Mode;
            return mode == stored.Mode ? stored : stored with { Mode = mode };
        }
    }

    // Загружаем профиль один раз на выбранную специализацию. Ошибка файла блокирует запись поверх него.
    private PveProfile StoredPlan
    {
        get
        {
            if (_pveProfile != null)
                return _pveProfile;
            try
            {
                var saved = _pveStore.Load(Profile.Character, Profile.Spec, Active?.Name);
                return _pveProfile = IsCraft(saved.Mode) ? saved with { Mode = PveMode.Hunt } : saved;
            }
            catch (Exception ex) when (IsUserError(ex))
            {
                _pveLoadError = ex.Message;
                return _pveProfile = new(Profile.Character, Profile.Spec, null);
            }
        }
    }

    // Получаем ротацию по сохранённому имени. Отсутствие совпадения требует нового выбора.
    private Rotation? PveRotation => Profile.Rotations.FirstOrDefault(r => r.Name == Plan.Rotation);
    // Кнопка запуска учитывает загрузку профиля, открытый редактор и замечания проверки.
    private bool CanPlay => _pveLoadError == null && _pveForm == null && CheckPve().CanStart;

    // При изменении персонажа сбрасываем старое состояние. Изменение участвующей ротации останавливает тренировку.
    private void PveLibraryChanged(Specialization next)
    {
        bool change = next.Character != Profile.Character || next.Spec != Profile.Spec;
        if (change || PveActive && Plan.NeedsRotation &&
            next.Rotations.FirstOrDefault(r => r.Name == Plan.Rotation) != PveRotation)
        {
            if (PveActive)
            {
                _trial!.Stop(change ? "Смена профиля · повторный запуск вручную" : "Ротация изменена · проверьте профиль");
                SyncTrial();
            }
            if (change)
            {
                _pveProfile = null;
                _review = null;
                _pveForm = null;
                _trial = null;
                _reportPath = _pveLoadError = _pveError = null;
            }
        }
    }

    // Единая обработка команд, сохранения и ошибок. В случае сбоя останавливаем таймер.
    private void PveAction(Action action)
    {
        try
        {
            _pveError = null;
            action();
            SyncTrial();
        }
        catch (Exception ex) when (IsUserError(ex))
        {
            _pveClock.Stop();
            _trial?.Pause();
            _pveError = ex.Message;
        }
        RefreshPve();
    }

    // Обновляем только затронутые панели. Чужой открытый редактор не должен потерять ввод при очередном шаге.
    private void RefreshPve(bool controls = true)
    {
        if (controls)
            RefreshSessionTools();
        _status.Content = StatusBar();
        if (OnTrialPage || (_section is Section.Pvp or Section.Modules) && !PveActive)
            DrawBody();
    }

    // Сначала записываем параметры. Выбор профессии не должен подменить последний режим боевой вкладки.
    private void SetPlan(PveProfile next)
    {
        if (PveActive || _pveLoadError != null)
            return;
        if (next.Mode is PveMode.Skin or PveMode.SkinRoute)
            next = next with { SkinByRoute = next.Mode == PveMode.SkinRoute };
        var stored = IsCraft(next.Mode) ? next with { Mode = StoredPlan.Mode } : next;
        _pveStore.Save(stored);
        // Подтверждение проверяет весь профиль партии. Если поменяли даже резерв
        // мест в другой форме, прежняя партия требует нового предпросмотра.
        var previous = StoredPlan with { Mode = stored.Mode };
        if (next.Mode == PveMode.Disenchant || stored != previous)
            _review = null;
        _pveProfile = stored;
        _pveForm = null;
        _trial = null;
        _reportPath = null;
    }

    // Одна команда обслуживает запуск, паузу и продолжение. Для боя используются локальные снимки и учебные эффекты.
    private void RunPve()
    {
        if (PveActive)
        {
            if (_trial!.Running) _trial.Pause();
            else _trial.Resume();
            return;
        }
        if (!CanPlay)
            return;
        _pveStore.Save(StoredPlan);
        // Отдельный пример на каждую встречу. Проценты здесь заданы сценарием тренировки.
        var saved = PveRotation;
        EncounterOutcome Resolve(Encounter situation)
        {
            if (saved == null)
                throw new InvalidDataException("Выберите ротацию для учебного боя.");
            var sample = new CombatSample
            {
                Health = situation.Attacked ? 30 : 85,
                Attacked = situation.Attacked, Interruptible = situation.Boss,
                Enemies = situation.Enemies, Target = situation.Boss ? TargetKind.Boss : TargetKind.Creature
            };
            var duel = TrainingDuel.Play(_preview, saved, sample);
            var first = duel.Steps.FirstOrDefault()?.Ability;
            var last = duel.Steps.LastOrDefault()?.Ability;
            return new(first == last ? first : $"{first} → {last}", sample.TargetHealth, duel.Final.TargetHealth,
                duel.Applied, duel.Duration, duel.Reason);
        }
        _trial = PveSession.Training(Plan, Resolve, Plan.Mode == PveMode.Disenchant ? Bag : null,
            Plan.UsesQuests || Plan.Combined ? _pveStore.Progress(Plan) : null);
        _reportPath = null;
        _body.ScrollToTop();
    }

    // До конца такта держим ссылку на исходный сеанс. В середине такта он может
    // завершиться, пока пользователь смотрит другую профессию или раздел PvE.
    private void TickPve(bool fast)
    {
        var run = _session;
        if (run is not { Running: true, WaitingForPlayer: false })
            return;
        try
        {
            if (fast) run.PlayToDecision();
            else run.Step();
            SyncTrial();
            RefreshPve(!PveActive || run.WaitingForPlayer);
            if (run.WaitingForPlayer && OnTrialPage)
                _body.ScrollToTop();
        }
        catch (Exception ex) when (IsUserError(ex))
        {
            _pveClock.Stop();
            run.Pause();
            _pveError = ex.Message;
            RefreshPve();
        }
    }

    // Даже при остановке с соседней вкладки отчёт принадлежит исходному сеансу.
    private void SyncTrial()
    {
        if (_session is { Running: true, WaitingForPlayer: false } && IsLoaded)
            _pveClock.Start();
        else
            _pveClock.Stop();
        if (_session is { } quest && (quest.Profile.UsesQuests || quest.Profile.Combined))
            _pveStore.SaveProgress(quest.Profile, quest.Book);
        if (_session?.Report is { } report && _reportPath == null)
            _reportPath = _pveStore.SaveReport(report);
    }

    // При закрытии окна выключаем таймер и фиксируем причину завершения без автоматического возобновления.
    private void ClosePve()
    {
        _pveClock.Stop();
        if (!PveActive)
            return;
        try
        {
            _trial!.Stop("Окно закрыто · автоматическое продолжение выключено");
            SyncTrial();
        }
        catch (Exception ex) when (IsUserError(ex)) { _pveError = ex.Message; }
    }
}
