using Sirus.Core.Host;
using Sirus.Core.Logic;
using Sirus.Core.Logic.Pve;
using System.Windows.Threading;

namespace Sirus.Desktop;

internal sealed partial class Dashboard
{
    private readonly PveStore _pveStore;
    private readonly DispatcherTimer _pveClock = new() { Interval = TimeSpan.FromSeconds(1) };
    private PveSession? _trial;
    private PveProfile? _pveProfile;
    private string? _pveError, _pveLoadError, _reportPath;
    private PveForm? _pveForm;
    private BagReview? _review;
    private BagReview Bag => _review ??= new BagReview(Plan);
    private bool PveActive => _trial != null && _trial.State != SessionState.Stopped;
    private PveProfile Plan
    {
        get
        {
            if (_pveProfile != null)
                return _pveProfile;
            try { return _pveProfile = _pveStore.Load(Profile.Character, Profile.Spec, Active?.Name); }
            catch (Exception ex) when (IsUserError(ex))
            {
                _pveLoadError = ex.Message;
                return _pveProfile = new(Profile.Character, Profile.Spec, null);
            }
        }
    }

    private Rotation? PveRotation => Profile.Rotations.FirstOrDefault(r => r.Name == Plan.Rotation);
    private bool CanPlay => _pveLoadError == null && _pveForm == null &&
        (Plan.Mode != PveMode.Disenchant || !Bag.Confirmed && Bag.Count > 0) &&
        (!Plan.NeedsRotation || PveRotation is { Rules.Length: > 0 });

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

    private void RefreshPve(bool controls = true)
    {
        if (controls)
            _tools.Content = SessionTools();
        _status.Content = StatusBar();
        if (_section == Section.Pve)
            DrawBody();
    }

    private void SetPlan(PveProfile next)
    {
        if (PveActive || _pveLoadError != null)
            return;
        _pveStore.Save(next);
        _pveProfile = next;
        _review = null;
        _pveForm = null;
        _trial = null;
        _reportPath = null;
    }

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
        _pveStore.Save(Plan);
        var saved = PveRotation;
        string? Suggest(Encounter situation)
        {
            if (saved == null)
                return null;
            var sample = new CombatSample
            {
                Health = situation.Attacked ? 30 : 85,
                Attacked = situation.Attacked, Interruptible = situation.Boss,
                Enemies = situation.Enemies, Target = situation.Boss ? TargetKind.Boss : TargetKind.Creature
            };
            return _preview.Evaluate(saved, sample).Selected?.Rule.Ability;
        }
        _trial = new PveSession(Plan, Suggest, Plan.Mode == PveMode.Disenchant ? Bag : null);
        _reportPath = null;
        _body.ScrollToTop();
    }

    private void TickPve(bool fast)
    {
        if (_trial is not { Running: true, WaitingForPlayer: false })
            return;
        try
        {
            if (fast) _trial.PlayToDecision();
            else _trial.Step();
            SyncTrial();
            RefreshPve(!PveActive || _trial.WaitingForPlayer);
        }
        catch (Exception ex) when (IsUserError(ex))
        {
            _pveClock.Stop();
            _trial.Pause();
            _pveError = ex.Message;
            RefreshPve();
        }
    }

    private void SyncTrial()
    {
        if (_trial is { Running: true, WaitingForPlayer: false } && IsLoaded)
            _pveClock.Start();
        else
            _pveClock.Stop();
        if (_trial?.Report is { } report && _reportPath == null)
            _reportPath = _pveStore.SaveReport(report);
    }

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
