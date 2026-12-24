using AutoPulse.Core;
using Xunit;

namespace AutoPulse.Tests;

public class UrgencyTests
{
    [Fact]
    public void EveryScenarioHasAnAreaAndDefaultsToStoppingWhenUncertain()
    {
        Assert.Equal(10, Urgency.Rules.Select(rule => rule.Category).Distinct().Count());
        Assert.True(Urgency.Rules.Count >= 20);
        foreach (var rule in Urgency.Rules)
        {
            Assert.NotNull(Parts.Get(rule.Part));
            Assert.Equal("https", new Uri(rule.Url).Scheme);
            Assert.Contains(Urgency.Stop, Urgency.Evaluate(rule, null, null).Action);
            Assert.True(Urgency.Evaluate(rule, false, true).Critical);
            Assert.Equal(rule.Critical, Urgency.Evaluate(rule, true, false).Critical);
        }
    }
}
