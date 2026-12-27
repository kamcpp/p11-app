using Cause = MatchFeed.RestartCause;
using Kind = MatchFeed.RestartKind;

internal static class MatchStoppage
{
    public static bool RequiresWhistle(Cause cause) => cause is Cause.ContactFoul or Cause.Offside or
        Cause.DoubleTouch or Cause.KeeperHandling or Cause.KeeperHolding or Cause.RestartTimeout;

    public static string Caption(MatchFeed.RestartState restart) => restart.cause switch
    {
        Cause.Goal => "GOAL",
        Cause.ContactFoul => restart.kind == Kind.Penalty ? "FOUL · PENALTY" : "FOUL · FREE KICK",
        Cause.Offside => "OFFSIDE",
        Cause.DoubleTouch => "DOUBLE TOUCH",
        Cause.KeeperHandling => "KEEPER HANDLING",
        Cause.KeeperHolding => "KEEPER HOLDING",
        Cause.RestartTimeout => "RESTART TIME LIMIT",
        _ => restart.kind switch
        {
            Kind.ThrowIn => "THROW-IN",
            Kind.GoalKick => "GOAL KICK",
            Kind.Corner => "CORNER",
            Kind.Direct or Kind.Indirect => "FREE KICK",
            Kind.Penalty => "PENALTY",
            _ => null
        }
    };
}
