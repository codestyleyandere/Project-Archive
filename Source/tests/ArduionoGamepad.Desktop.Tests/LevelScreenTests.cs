using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Профиль прокачки и переходы во время учебной очереди.</summary>
public class LevelScreenTests
{
    /// <summary>При совмещении занятий видны контрольная точка и конфликт, требующий решения.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void CombinedProfileTracksCheckpointAndConflicts(int width, int height) => Run(home =>
    {
        var screen = Open(home, width, height);
        screen.Press("tab.Pve");
        screen.ChooseCombat(PveMode.Leveling);
        screen.Press("pve.run");
        screen.Press("pve.fast");
        Assert.Contains("3/5", screen.Find<TextBlock>("pve.savedStep").Text);
        screen.Capture("pve-level-invited");
        screen.Press("pve.dungeon.accept");
        screen.Press("pve.fast");
        Assert.Equal("40/40", screen.Find<TextBlock>("pve.progress").Text);
        Assert.Contains("4/5", screen.Find<TextBlock>("pve.resumedStep").Text);
        screen.Capture("pve-level");
        var next = Open(home, width, height);
        next.Press("tab.Pve");
        Assert.Equal("Остановлено", next.Find<TextBlock>("pve.state").Text);
        next.Press("pve.run");
        Assert.Equal("Остановлено", next.Find<TextBlock>("pve.state").Text);
        Assert.Contains("уже достигнут", next.Find<TextBlock>("pve.current").Text);
        next.Press("pve.level.reset");
        next.Choose("pve.example", (int)LevelExample.Uncertain);
        Assert.False(next.Find<Button>("pve.run").IsEnabled);
        next.Press("pve.edit");
        next.Press("pve.field.levelFresh");
        next.Press("pve.field.autoGroup");
        next.Capture("pve-level-options");
        next.Press("pve.save");
        next.Press("pve.run");
        next.Press("pve.fast");
        next.Capture("pve-level-review");
        next.Press("pve.run");
        Assert.False(next.Find<Button>("pve.withoutSalvage").IsEnabled);
        next.Press("pve.run");
        next.Press("pve.withoutSalvage");
        next.Press("pve.fast");
        Assert.EndsWith("/ 0", next.Find<TextBlock>("pve.workLoot").Text);
        next.Choose("pve.work", (int)SideJob.Hunt);
        next.Choose("pve.example", (int)LevelExample.ReachLevel);
        next.Press("pve.run");
        next.Press("pve.fast");
        Assert.Equal("40/40", next.Find<TextBlock>("pve.progress").Text);
        Assert.Equal("Продолжения не было", next.Find<TextBlock>("pve.resumedStep").Text);
        next.Capture("pve-level-in-dungeon");
    });
}
