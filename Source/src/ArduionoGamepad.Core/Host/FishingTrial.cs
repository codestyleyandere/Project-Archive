using ArduionoGamepad.Core.Logic;

namespace ArduionoGamepad.Core.Host;

/// <summary>Восемь минут учебной рыбалки проходят по событиям примера без ожидания в реальном времени.</summary>
public static class FishingTrial
{
    /// <summary>Проигрывает восемь условных минут без ожидания. Можно подставить часы и пример потери удочки.</summary>
    public static FishingReport Run(FishingPlan plan, TimeProvider? clock = null, bool lostRod = false)
    {
        var fishing = new FishingSession(plan, clock);
        int? slots = plan.FreeSlots;
        void Cast(int id, int start, int end, CatchKind kind)
        {
            if (!fishing.BeginCast(id, TimeSpan.FromSeconds(start), inPool: plan.Character.Fishing.Number == 2))
                return;
            bool received = kind is CatchKind.TargetFish or CatchKind.OtherItem;
            if (received && slots is > 0)
                slots--;
            fishing.FinishCast(id, TimeSpan.FromSeconds(end), kind, received ? 1 : 0, slots);
        }

        Cast(1, 10, 60, CatchKind.TargetFish);
        Cast(2, 70, 120, CatchKind.OtherItem);
        Cast(3, 130, 180, CatchKind.TargetFish);
        Cast(4, 190, 240, CatchKind.Empty);
        var pause = TimeSpan.FromMinutes(4);
        var resume = TimeSpan.FromMinutes(6);
        if (lostRod)
        {
            fishing.LoseRod(pause);
            fishing.RestoreRod(resume);
        }
        else
            fishing.Pause(pause);
        fishing.Resume(resume);
        Cast(5, 370, 480, CatchKind.TargetFish);
        return fishing.Stop(TimeSpan.FromMinutes(8), "Тестовые события закончились");
    }
}
