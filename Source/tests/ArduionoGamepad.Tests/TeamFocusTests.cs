using ArduionoGamepad.Core.Logic.Pvp;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Учебная оценка общих целей по доступным участникам.</summary>
public class TeamFocusTests
{
    private static readonly PvpProfile Arena = new("Альдор", "Бой", null)
    {
        Mode = PvpMode.Arena, TeamSize = 3, AutoAccept = true, Example = MatchExample.LostState
    };

    /// <summary>Изменение числа соперников и пропуск кадра сохраняют ручной выбор.</summary>
    [Theory]
    [InlineData(3, PvpRole.Fighter, 1)]
    [InlineData(3, PvpRole.Healer, 0)]
    [InlineData(2, PvpRole.Guard, 1)]
    public void TwoThenOneOpponentChooseHealerAndManualChoiceSurvivesAFrameGap(int size, PvpRole role, int healer)
    {
        var run = new PvpSession(Arena with { TeamSize = size, Role = role });
        Assert.Null(run.Selections);
        run.Step();
        run.Step();
        Assert.Equal(2, run.Selections!.Allies[healer]);
        Assert.False(run.Frame!.Allies[healer].TookDamage);
        Assert.Equal(size - 1, run.Selections.Enemies[0]);
        run.ChooseFocus("Яр");
        Assert.Equal(size, run.Selections.Enemies[0]);
        run.Step();
        Assert.Equal(1, run.Selections.Allies[healer]);
        Assert.Equal("Ясень", run.Frame!.Mark);
        Assert.Equal("Яр", run.Target);
        Assert.Equal(1, run.Selections.Enemies[0]);
        run.Step();
        Assert.True(run.NeedsRefresh);
        Assert.Null(run.Selections);
        Assert.Null(run.Target);
        Assert.Null(run.Suggestion);
        run.RefreshExample();
        run.Resume();
        Assert.Null(run.Selections);
        run.Step();
        Assert.Equal("Яр", run.Target);
        Assert.True(run.Frame!.Allies[healer].TookDamage);
        run.Stop();
        Assert.Null(run.Focus);
        Assert.Null(run.Selections);
    }

    /// <summary>Выбор союзника не делает его вражеской целью и не умножает счётчик.</summary>
    [Fact]
    public void FriendlyFocusDoesNotTargetAnEnemyAndChoosingAgainDoesNotInflateCounts()
    {
        var run = new PvpSession(Arena);
        run.Step();
        run.Step();
        run.ChooseFocus("Ясень");
        run.ChooseFocus("Ясень");
        Assert.Equal([2, 1, 0], run.Selections!.Enemies.ToArray());
        run.ChooseFocus("Мира");
        Assert.Equal([2, 0, 0], run.Selections.Enemies.ToArray());
        run.ChooseFocus(null);
        Assert.Equal([2, 0, 0], run.Selections.Enemies.ToArray());
    }

    /// <summary>Погибшие участники и неизвестный выбор исключены из подсчёта.</summary>
    [Fact]
    public void DeadPlayersAndUnknownSelectionsDoNotContributeToCounts()
    {
        var turn = MatchExamples.Frame(Arena with { Character = "Мира" }, 1, 0);
        var first = TeamFocus.Count(turn, "Яр");
        Assert.Equal(0, first.Allies[0]);
        Assert.Equal(2, first.Allies[1]);
        var changed = turn with
        {
            Allies = turn.Allies.SetItem(0, turn.Allies[0] with { Health = 0 }),
            Enemies = turn.Enemies.SetItem(0, turn.Enemies[0] with { SelectedOpponent = -1 })
                .SetItem(1, turn.Enemies[1] with { SelectedOpponent = 100 })
        };
        var counted = TeamFocus.Count(changed, "Яр");
        Assert.Equal([0, 1, 0], counted.Allies.ToArray());
        Assert.Equal([2, 0, 0], counted.Enemies.ToArray());
    }
}
