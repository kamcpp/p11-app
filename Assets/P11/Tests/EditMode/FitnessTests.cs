// The fitness warning and the forfeit note (P11 todo 1.5.72, ADR-0395, ADR-0396), as the web's fitness_test.
using NUnit.Framework;
using P11.Protocol;
using P11.Protocol.Rest;

public class FitnessTests
{
    [Test]
    public void ATeamIsWarnedUnder16FitAndToldOfAForfeitUnder11()
    {
        Assert.IsNull(Fitness.Warning("Mine FC", 16, 22));
        StringAssert.Contains("only 15 of 22 Players fit", Fitness.Warning("Mine FC", 15, 22));
        StringAssert.Contains("Under 11", Fitness.Warning("Mine FC", 15, 22));
        StringAssert.Contains("Fewer than 11 fit now. Under 11 at kick-off means a league or cup forfeit", Fitness.Warning("Mine FC", 10, 22));
    }

    [Test]
    public void AForfeitedMatchSaysWhoForfeitedIt()
    {
        var m = new MatchOut { HomeName = "Home FC", AwayName = "Away FC", ForfeitedBy = "home" };
        Assert.AreEqual(", forfeited by Home FC", Fitness.ForfeitNote(m));
        m.ForfeitedBy = "both";
        Assert.AreEqual(", forfeited by both", Fitness.ForfeitNote(m));
        m.ForfeitedBy = null;
        Assert.AreEqual("", Fitness.ForfeitNote(m));
    }
}
