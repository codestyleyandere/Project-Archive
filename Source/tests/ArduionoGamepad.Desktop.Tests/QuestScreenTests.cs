using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Восстановление цепочки и ручной выбор следующего действия.</summary>
public class QuestScreenTests
{
    /// <summary>Сохранённые шаги переживают перезапуск, а открытый вопрос не разрешается автоматически.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void CheckpointsPersistAndPromptsAreExplicit(int width, int height) => Run(home =>
    {
        var screen = Open(home, width, height);
        screen.Press("tab.Pve");
        screen.ChooseCombat(PveMode.Quest);
        screen.Press("pve.run");
        for (int i = 0; i < 9; ++i) screen.Press("pve.step");
        Assert.Contains("3/5", screen.Find<TextBlock>("pve.questCounts").Text);
        screen.Press("pve.stop");
        var next = Open(home, width, height);
        next.Press("tab.Pve");
        Assert.Equal("Остановлено", next.Find<TextBlock>("pve.state").Text);
        Assert.Contains("3/5", next.Find<TextBlock>("pve.questCounts").Text);
        next.Press("pve.run");
        next.Press("pve.step");
        Assert.Contains("4/5", next.Find<TextBlock>("pve.questCounts").Text);
        next.Press("pve.fast");
        Assert.Contains("40", next.Find<TextBlock>("pve.level").Text);
        next.Capture("pve-quests-complete");
        next.Press("pve.quest.reset");
        next.Choose("pve.example", (int)QuestExample.AfterTrip);
        next.Press("pve.run");
        Assert.Contains("осталось 1", next.Find<TextBlock>("pve.questNext").Text);
        next.Capture("pve-quests");
        next.Press("pve.stop");
        next.Choose("pve.example", (int)QuestExample.Unknown);
        next.Press("pve.edit");
        next.Choose("pve.field.reward", (int)Reward.Ask);
        next.Capture("pve-quest-options");
        next.Press("pve.save");
        next.Press("pve.run");
        next.Press("pve.fast");
        Assert.Equal("Жду решения", next.Find<TextBlock>("pve.state").Text);
        next.Capture("pve-quest-help");
        next.Press("pve.run");
        Assert.False(next.Find<Button>("pve.answer.confirm").IsEnabled);
        next.Press("pve.run");
        next.Press("pve.answer.confirm");
        next.Press("pve.fast");
        next.Press("pve.answer.armor");
        next.Press("pve.fast");
        next.Press("pve.answer.weapon");
        next.Press("pve.fast");
        Assert.StartsWith("1000 /", next.Find<TextBlock>("pve.xp").Text);
        Assert.Equal("Остановлено", next.Find<TextBlock>("pve.state").Text);
    });
}
