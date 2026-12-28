using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Logic.Pve;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Сценарии зачёта, ручной сдачи и продолжения заданий по журналу.</summary>
public class QuestTests
{
    // Готовит профиль для выбранного задания.
    internal static PveProfile Plan(QuestExample example = QuestExample.Journey) =>
        new("Эльза", "Свет", "Демо") { Mode = PveMode.Quest, Quest = new() { Example = example } };
    // Открывает учебный сеанс с необязательным сохранённым шагом.
    internal static PveSession Start(QuestExample example, QuestProgress? saved = null) =>
        PveSession.Training(Plan(example), DuelFixture.Victory, saved: saved);

    /// <summary>Запись о четырёх из пяти важнее старой точки сохранения и не удваивает добычу.</summary>
    [Fact]
    public void JournalFourOfFiveOverridesCheckpointWithoutDuplicatingLoot()
    {
        var saved = QuestProgress.Initial(QuestExample.AfterTrip);
        Assert.Equal(3, saved.Items);
        var run = Start(QuestExample.AfterTrip, saved);
        Assert.Equal(4, run.Book.Items);
        Assert.Equal(1, run.Book.Needed);
        run.Step();
        Assert.Equal(5, run.Book.Items);
        Assert.Equal(QuestStep.Object, run.Book.Next);
        run.PlayToDecision();
        Assert.Single(run.Log, l => l.Text == "Амулет · 5/5");
        Assert.Equal(1000, run.Experience);
        Assert.Equal(2, run.QuestsCompleted);
        Assert.Equal(40, run.Book.Level);
        Assert.Equal(0, run.Book.Xp);
    }

    /// <summary>Ручная сдача не повторяется и не начисляет опыт ещё раз.</summary>
    [Fact]
    public void HandedInManuallyDoesNotGiveXpOrRepeatTurnIn()
    {
        var run = Start(QuestExample.HandedIn);
        Assert.True(run.Book.FirstDone);
        run.PlayToDecision();
        Assert.Single(run.Log, e => e.Text.StartsWith("Сдано"));
        Assert.Equal(600, run.Experience);
        Assert.Equal(1, run.QuestsCompleted);
        Assert.True(run.Book.SecondDone);
        var next = Start(QuestExample.HandedIn, run.Book);
        Assert.Equal(0, next.Experience);
        Assert.Equal(TimeSpan.Zero, next.Active);
        Assert.Equal(SessionState.Stopped, next.State);
    }

    /// <summary>Выбранная награда не отменяет требование предмета.</summary>
    [Fact]
    public void RequiredItemCannotBeSkippedEvenWithASelectedReward()
    {
        var incomplete = QuestProgress.Initial(QuestExample.Required) with { Selected = Reward.Weapon };
        var run = Start(QuestExample.Required, incomplete);
        run.CompleteQuest(false);
        Assert.False(run.Book.FirstDone);
        Assert.Equal(0, run.Experience);
        run.Step();
        Assert.Equal(QuestStep.TurnIn, run.Book.Next);
        run.Step();
        Assert.True(run.Book.FirstDone);
    }

    /// <summary>Неизвестная механика и нехватка добычи требуют подтверждения.</summary>
    [Theory]
    [InlineData(QuestExample.Unknown, QuestPrompt.Mechanic)]
    [InlineData(QuestExample.NoDrop, QuestPrompt.NeedItem)]
    public void UnknownMechanicAndMissingDropsWaitUntilExplicitConfirmation(QuestExample example, QuestPrompt prompt)
    {
        var run = Start(example);
        run.PlayToDecision();
        Assert.Equal(prompt, run.Question);
        Assert.True(run.WaitingForPlayer);
        var original = run.Book;
        run.Pause();
        run.AnswerQuest();
        run.Resume();
        run.Step();
        Assert.Equal(original, run.Book);
        run.AnswerQuest();
        run.AnswerQuest();
        run.PlayToDecision();
        Assert.True(run.Book.SecondDone);
        Assert.Equal(2, run.QuestsCompleted);
    }

    /// <summary>Проверка уровня не меняет состояние.</summary>
    [Fact]
    public void AtLevelHasNoSideEffects()
    {
        var run = Start(QuestExample.AtLevel);
        run.PlayToDecision();
        Assert.Equal(TimeSpan.Zero, run.Active);
        Assert.False(run.Book.FirstAccepted);
        Assert.Equal(0, run.Experience);
        Assert.Contains("уже достигнут", run.Current);
    }

    /// <summary>Один бой для двух заданий требует двух зачётов, повтор не даёт опыта.</summary>
    [Theory]
    [InlineData(Trail.Ranger)]
    [InlineData(Trail.Beacon)]
    public void SharedKillRequiresTwoCreditsAndRepeatedEventsDoNotDuplicateXp(Trail trail)
    {
        var plan = Plan() with { Quest = new() { Chain = trail, Example = QuestExample.Duplicate, Skin = true } };
        var run = PveSession.Training(plan, DuelFixture.Victory);
        run.PlayToDecision();
        Assert.Equal(40, run.Book.Level);
        Assert.Equal(1000, run.Experience);
        Assert.Equal(5, run.Book.Items);
        Assert.Equal(2, run.Kills);
        Assert.Equal(2, run.Skinned);
        Assert.Equal(4, run.Leather);
        Assert.True(run.Book.Activated);
        Assert.True(run.Book.Talked);
        Assert.Contains(run.Log, e => e.Text.Contains(plan.Quest.Story.Contact));
        Assert.Contains(run.Log, e => e.Text.Contains(plan.Quest.Story.Object));
        Assert.Equal(1000, run.Report!.Totals.Quests!.EarnedXp);
        Assert.NotEqual("—", run.Rate(run.Experience));
    }

    /// <summary>Зачёт одного задания не переносится на второе.</summary>
    [Fact]
    public void CreditForOneQuestIsNotPresumedForTheOtherQuest()
    {
        var run = Start(QuestExample.Journey);
        run.Step();
        run.Step();
        run.CreditWolf("a", true, false);
        run.CreditWolf("a", true, false);
        run.CreditWolf("b", true, false);
        Assert.False(run.Book.OtherWolfCredit);
        Assert.Equal(QuestStep.Hunt, run.Book.Next);
        run.CreditWolf("b", false, true);
        Assert.Equal(2, run.Kills);
        Assert.Equal(QuestStep.Gather, run.Book.Next);
    }

    /// <summary>Вручную выбранные награды отделены от автоматического распыления.</summary>
    [Fact]
    public void ManualRewardsAreSeparateAndNeverAutoDisenchanted()
    {
        var plan = Plan() with { Quest = new() { Preference = Reward.Ask },
            Salvage = new() { Mode = SalvageMode.Fresh } };
        var run = PveSession.Training(plan, DuelFixture.Victory);
        run.PlayToDecision();
        Assert.Equal(QuestPrompt.ChooseReward, run.Question);
        int before = run.Disenchanted;
        run.AnswerQuest(Reward.Armor);
        Assert.Equal(Reward.Armor, run.Book.Selected);
        run.PlayToDecision();
        Assert.Equal(400, run.Experience);
        Assert.Equal(QuestPrompt.ChooseReward, run.Question);
        run.AnswerQuest(Reward.Weapon);
        run.PlayToDecision();
        Assert.Equal(1000, run.Experience);
        Assert.Equal(before, run.Disenchanted);
    }

    /// <summary>Продолжение привязано к персонажу, зоне и цепочке заданий.</summary>
    [Fact]
    public void SavedProgressBelongsToCharacterZoneAndTrailNotOtherProfiles()
    {
        string home = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));
        try
        {
            var store = new PveStore(home);
            var p = Plan();
            store.Save(p);
            var run = Start(QuestExample.Journey);
            for (int i = 0; i < 9; i++) run.Step();
            Assert.Equal(3, run.Book.Items);
            store.SaveProgress(p, run.Book);
            var other = p with { Character = "Альдор" };
            store.Save(other);
            var next = new PveStore(home);
            Assert.Null(next.Progress(other));
            Assert.Null(next.Progress(p with { Quest = new() { Chain = Trail.Beacon } }));
            Assert.Null(next.Progress(p with { Quest = new() { Zone = "Горы" } }));
            Assert.Equal(run.Book, next.Progress(p with { Spec = "Защита" }));
            var resume = Start(QuestExample.Journey, next.Progress(p));
            resume.PlayToDecision();
            Assert.Equal(0, resume.Kills);
            Assert.Equal(2, resume.QuestsCompleted);
            Assert.Equal(2, resume.Log.Count(e => e.Text.StartsWith("Амулет ·")));
            next.SaveProgress(p, null);
            Assert.Null(new PveStore(home).Progress(p));
        }
        finally { if (Directory.Exists(home)) Directory.Delete(home, true); }
    }
}
