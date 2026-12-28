using System.Windows.Threading;
using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Logic.Pvp;

namespace ArduionoGamepad.Desktop;

// Управляет таймером тренировки, сменой персонажа, выбором ротации и сохранением отчёта PvP.

internal sealed partial class Dashboard
{
    private readonly DispatcherTimer _pvpClock = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly PvpStore _pvpStore;
    private PvpProfile? _pvpSettings;
    private PvpSession? _match;
    private string? _pvpError, _pvpLoadError, _pvpReportPath;
    // Сеанс занимает строку управления до остановки, в том числе во время паузы.
    private bool PvpActive => _match != null && _match.State != SessionState.Stopped;

    // Замена скрытого режима действует только на экране до первого пользовательского выбора.
    private PvpProfile MatchPlan
    {
        get
        {
            var plan = StoredMatch;
            if (Enabled(ModuleCatalog.ForMatch(plan.Mode)) || !Available(Section.Pvp)) return plan;
            var first = ModuleCatalog.Matches.First(m => Enabled(ModuleCatalog.ForMatch(m.Mode)));
            return plan with { Mode = first.Mode };
        }
    }

    // Выбор сохранён отдельно для каждой специализации. Ошибка чтения блокирует последующую запись.
    private PvpProfile StoredMatch
    {
        get
        {
            if (_pvpSettings != null) return _pvpSettings;
            try { return _pvpSettings = _pvpStore.Load(Profile.Character, Profile.Spec, Active?.Name); }
            catch (Exception ex) when (IsUserError(ex))
            {
                _pvpLoadError = ex.Message;
                return _pvpSettings = new(Profile.Character, Profile.Spec, null);
            }
        }
    }

    // Связываем подсказки матча с ротацией текущего профиля по названию.
    private Rotation? PvpRotation => Profile.Rotations.FirstOrDefault(r => r.Name == MatchPlan.Rotation);
    // Отсутствие подсказок допустимо. Выбранная ротация должна существовать и иметь правила.
    private bool CanStartPvp => !PveActive && _pvpLoadError == null &&
        (MatchPlan.Rotation == null || PvpRotation is { Rules.Length: > 0 });

    // Завершаем текущий пример до смены персонажа или участвующей ротации.
    private void PvpLibraryChanged(Specialization next)
    {
        bool changed = next.Character != Profile.Character || next.Spec != Profile.Spec;
        if (PvpActive && (changed || MatchPlan.Rotation != null &&
            next.Rotations.FirstOrDefault(r => r.Name == MatchPlan.Rotation) != PvpRotation))
        {
            _match!.Stop(changed ? "Смена профиля · запуск вручную" : "Ротация изменилась · проверьте выбор");
            SyncMatch();
        }
        if (!changed) return;
        _pvpSettings = null;
        _match = null;
        _pvpError = _pvpLoadError = _pvpReportPath = null;
    }

    // Обновляем таймер, панель и отчёт после команды. При ошибке оставляем матч на паузе.
    private void PvpAction(Action action)
    {
        try
        {
            _pvpError = null;
            action();
            SyncMatch();
        }
        catch (Exception ex) when (IsUserError(ex))
        {
            _pvpClock.Stop();
            _match?.Pause();
            _pvpError = ex.Message;
        }
        RefreshSessionTools();
        _status.Content = StatusBar();
        if (_section == Section.Pvp || (OnTrialPage || _section == Section.Modules) && !PvpActive)
            DrawBody();
    }

    // Запрещаем смену параметров текущей тренировки до её завершения.
    private void SetMatch(PvpProfile next)
    {
        if (PvpActive || PveActive || _pvpLoadError != null) return;
        PvpAction(() => SaveMatchSettings(next));
    }

    /// <summary>Общий путь сохранения для формы и именного профиля. Ошибку показывает вызвавшая страница.</summary>
    private void SaveMatchSettings(PvpProfile next)
    {
        _pvpStore.Save(next);
        _pvpSettings = next;
        _match = null;
        _pvpReportPath = null;
    }

    // Открываем учебный матч с необязательной подсказкой либо меняем состояние уже текущего.
    private void RunMatch()
    {
        if (PvpActive)
        {
            if (_match!.Running) _match.Pause();
            else _match.Resume();
            return;
        }
        if (!CanStartPvp) return;
        _pvpStore.Save(MatchPlan);
        var rotation = PvpRotation;
        string? Suggest(PvpExampleState state)
        {
            if (rotation == null) return "подсказки ротации выключены";
            var sample = new CombatSample
            {
                Health = state.Player.Health, TargetHealth = state.Target.Health, AllyHealth = state.Partner.Health,
                Distance = state.Target.Distance, Target = state.Friendly ? TargetKind.Ally : TargetKind.EnemyPlayer,
                Enemies = state.EnemyCount, Attacked = state.Attacked,
                Interruptible = !state.Friendly && state.Target.Casting
            };
            if (_preview.Evaluate(rotation, sample).Selected is not { } decision) return null;
            var rule = decision.Rule;
            var who = rule.Aim switch
            {
                Aim.Self => state.Player.Name, Aim.Ally => state.Partner.Name, _ => state.Target.Name
            };
            return $"{rule.Ability} → {who} · №{decision.Priority} · {rule.Key}";
        }
        _match = new PvpSession(MatchPlan, Suggest);
        _pvpReportPath = null;
        _body.ScrollToTop();
    }

    // Разделяем ручной шаг и ускоренное воспроизведение, сохраняя итог после завершения.
    private void TickMatch(bool fast)
    {
        if (_match is not { Running: true } match || match.Phase == PvpPhase.Invitation) return;
        PvpAction(() =>
        {
            if (fast) match.ToDecision();
            else match.Step();
        });
        if (_section == Section.Pvp && (match.Waiting || !match.Running)) _body.ScrollToTop();
    }

    // Ожидание решения пользователя останавливает таймер, сохраняя текущую тренировку.
    private void SyncMatch()
    {
        if (IsLoaded && _match is { Running: true, Waiting: false }) _pvpClock.Start();
        else _pvpClock.Stop();
        if (_match?.Report is { } report && _pvpReportPath == null)
            _pvpReportPath = _pvpStore.SaveReport(report);
    }

    // Не оставляем очередь или работу таймера после закрытия окна.
    private void CloseMatch()
    {
        _pvpClock.Stop();
        if (!PvpActive) return;
        try
        {
            _match!.Stop("Окно закрыто · автоматическое продолжение выключено");
            SyncMatch();
        }
        catch (Exception ex) when (IsUserError(ex)) { _pvpError = ex.Message; }
    }
}
