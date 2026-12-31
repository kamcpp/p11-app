// The events panel's words for each event (P11 ADR-0344), the web viewer's list's: a Player named where known.
using System;

namespace P11.Protocol
{
    public static class EventWords
    {
        /// <summary>An event's words; `name` names a Player by its id.</summary>
        public static string Of(MatchEvent e, Func<string, string> name) => e.Kind switch
        {
            EventKind.Goal => $"{(e.OwnGoal ? "own goal" : "goal")}: {name(e.PlayerId)}" +
                              (string.IsNullOrEmpty(e.Assist) ? "" : $", assist {name(e.Assist)}"),
            EventKind.Card => $"{(e.Card == CardColor.Red ? "red" : "yellow")} card: {name(e.PlayerId)}",
            EventKind.Substitution => $"substitution: {name(e.PlayerOn)} on for {name(e.PlayerOff)}",
            EventKind.PhaseChanged => e.Phase switch
            {
                Phase.HalfTime => "half time",
                Phase.SecondHalf => "second half",
                Phase.Finished => "full time",
                _ => "kick-off",
            },
            EventKind.TacticsChanged => "tactics changed",
            EventKind.Tackle => $"{(e.Slide ? "slide tackle" : "tackle")}: {name(e.PlayerId)} on {name(e.Target)}, " + e.Outcome switch
            {
                "won" => "won the ball",
                "knocked_away" => "knocked it away",
                "foul" => "a foul",
                _ => "",
            },
            EventKind.Exhausted => $"exhausted: {name(e.PlayerId)} off",
            EventKind.Foul => $"foul: {name(e.PlayerId)} on {name(e.Target)}, {Restart(e.Restart)}",
            EventKind.Offside => $"offside: {name(e.PlayerId)}",
            EventKind.Infringement => e.Offense switch
            {
                "keeper_handling" => "handball, keeper",
                "keeper_holding" => "keeper holding",
                "second_touch" => "double touch",
                _ => "offense",
            } + $": {name(e.PlayerId)}",
            // a side below seven Players (P11 ADR-0482)
            EventKind.Abandoned => $"match stopped: {(e.Side == Side.Home ? "home" : "away")} has fewer than seven Players",
            EventKind.Restart => Restart(e.Restart),
            EventKind.Save => $"save: {name(e.PlayerId)} {(e.Caught ? "catches" : "parries")} {name(e.Target)}'s shot",
            _ => "",
        };

        /// <summary>Whether an event is a key moment, a link in a replay's list (P11 ADR-0365): a goal, a card, a save.</summary>
        public static bool KeyMoment(MatchEvent e) => e.Kind is EventKind.Goal or EventKind.Card or EventKind.Save;

        /// <summary>Where a key moment's replay starts, a tick: 3 seconds (30 ticks) before it.</summary>
        public static uint MomentStart(MatchEvent e) => e.Tick < 30 ? 0 : e.Tick - 30;

        static string Restart(string kind) => kind switch
        {
            "throw_in" => "throw-in",
            "corner_kick" => "corner",
            "goal_kick" => "goal kick",
            "direct_free_kick" => "free kick",
            "indirect_free_kick" => "indirect free kick",
            "penalty_kick" => "penalty",
            "kick_off" => "kick-off",
            _ => "",
        };
    }
}
