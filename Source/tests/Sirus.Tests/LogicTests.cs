using Sirus.Core.Logic;
using Sirus.Core.Model;
using Xunit;

namespace Sirus.Tests;

public sealed class LogicTests
{
    private static readonly Intent Press = new(new HidKey(10), IntentKind.KeyDown, 2, "Образец");
    private static readonly Intent Release = Press with { Kind = IntentKind.KeyUp, Priority = 1 };
    private static readonly WorldSnapshot Ready = Samples.Snapshot();

    [Fact]
    public void OrdersByPriorityPreservesTiesAndKeepsOnlyTheBestDuplicate()
    {
        var first = Press with { Key = new HidKey(20), Priority = 10 };
        var second = Press with { Priority = 10 };
        var source = new List<Intent> { Press, first, Release, second };
        IIntentPlanner planner = new IntentPlanner(source);
        source.Clear();
        var selected = planner.Plan(Ready, new GcdBudget(Ready, 100));
        Assert.Equal(new[] { first, second, Release }, selected);
        Assert.Throws<NotSupportedException>(() => ((IList<Intent>)selected).Clear());
    }

    [Theory]
    [InlineData(1000, 1000, 0, true)]
    [InlineData(1500, 1501, 0, false)]
    [InlineData(1250, 1400, 150, true)]
    [InlineData(1250, 1400, 149, false)]
    [InlineData(1250, 0, 500, false)]
    [InlineData(1250, 0, -1, false)]
    public void PlanningNeverBypassesActualReadiness(int horizon, int gcdMs, int age, bool planned)
    {
        var sample = Ready with { GcdActive = true, GcdRemainingMs = gcdMs };
        var budget = new GcdBudget(sample, sample.TimestampMs + age, horizon);
        var planner = new IntentPlanner([Press, Release]);
        var plan = planner.Plan(sample, budget);
        Assert.Equal(planned, plan.Contains(Press));
        Assert.Contains(Release, plan);
        var validator = new IntentValidator();
        Assert.False(validator.Validate(Press, sample, budget, out var rejected));
        Assert.NotNull(rejected);
        Assert.True(validator.Validate(Release, sample, budget, out var accepted));
        Assert.Null(accepted);
    }

    [Fact]
    public void RejectsInvalidBudgetAndMismatchedTimestamps()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new GcdBudget(Ready, 100, 999));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GcdBudget(Ready, 100, 1501));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GcdBudget(Ready with { GcdRemainingMs = -1 }, 100));
        var budget = new GcdBudget(Ready, 101);
        IIntentValidator validator = new IntentValidator();
        Assert.True(validator.Validate(Press, Ready, budget, out var reason));
        Assert.Null(reason);
        Assert.False(validator.Validate(Press, Ready with { TimestampMs = 101 }, budget, out _));
        Assert.False(validator.Validate(Press, Ready, default, out _));
        Assert.False(validator.Validate(Press, Ready, new GcdBudget(Ready, 600), out _));
    }

    [Fact]
    public void InvalidSamplesCarryReasonsAndCannotBeExecuted()
    {
        var validator = new IntentValidator();
        var budget = new GcdBudget(Ready, 100);
        foreach (var invalid in new[] { Press with { Reason = " " }, Press with { Kind = (IntentKind)999 },
                     Press with { Key = default }, Press with { Kind = IntentKind.MouseMove } })
        {
            Assert.False(validator.Validate(invalid, Ready, budget, out string? reason));
            Assert.False(string.IsNullOrWhiteSpace(reason));
        }
        foreach (var sample in new[] { Ready with { Health = 0 }, Ready with { Health = 101 },
                     Ready with { IsCasting = true }, Ready with { GcdRemainingMs = 2 } })
            Assert.False(validator.Validate(Press, sample, budget, out _));
    }

    [Fact]
    public void SessionLifecycleIsExplicit()
    {
        SessionState state = SessionState.Stopped;
        state = Fsm.Next(state, SessionCommand.Start);
        Assert.Equal(SessionState.Running, state);
        Assert.Throws<InvalidOperationException>(() => Fsm.Next(state, SessionCommand.Start));
        state = Fsm.Next(state, SessionCommand.Pause);
        Assert.Equal(SessionState.Paused, state);
        Assert.Equal(SessionState.Stopped, Fsm.Next(state, SessionCommand.Stop));
        state = Fsm.Next(state, SessionCommand.Resume);
        Assert.Equal(SessionState.Running, state);
        state = Fsm.Next(state, SessionCommand.Stop);
        Assert.Equal(SessionState.Stopped, Fsm.Next(state, SessionCommand.Stop));
        Assert.Throws<InvalidOperationException>(() => Fsm.Next(state, SessionCommand.Resume));
    }
}
