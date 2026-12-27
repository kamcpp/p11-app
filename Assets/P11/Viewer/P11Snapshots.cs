// P11's frames as the Stadium Viewer draws them (step 1.6.4): each MatchFrame of the protocol layer a
// StadiumSnapshot, the lab viewer's own picture. P11's Pitch runs 0 to 105 by 0 to 68 meters; the viewer's is
// centered, its goals at ±52.5. P11's frames carry no kicks: a kick is seen where the ball leaps away from a
// Player, so the footballers still swing at it.
using System;
using System.Collections.Generic;
using P11.Protocol;
using Vexus.Viewer.World;

namespace P11.Viewer
{
    public sealed class P11Snapshots
    {
        /// <summary>The Pitch's half length and half width, meters.</summary>
        public const float HalfLength = 52.5f, HalfWidth = 34f;

        /// <summary>A kick seen: the ball faster by this much (m/s) from one frame to the next, by a Player.</summary>
        const float KickLeap = 4f;

        /// <summary>How near the ball a Player must be to have kicked it, meters.</summary>
        const float KickReach = 1.6f;

        /// <summary>The sides' names and colors, as the Watch list gives them (the web viewer's blue and red).</summary>
        public string HomeName = "Home", AwayName = "Away";
        public string HomeColor = "#1E63D6", AwayColor = "#E0262B";
        /// <summary>The sides' trims (their kits' second colors, P11 ADR-0340).</summary>
        public string HomeTrim = "#FFFFFF", AwayTrim = "#FFFFFF";

        /// <summary>Whether the stream carries no Stamina nor Condition (a viewer 30 seconds behind): then no bars; else
        /// a 0 is an empty bar, shown (kam: "dont do it, show it empty").</summary>
        public bool Stripped;

        /// <summary>The Players' names by id, as far as they are known (a Bot's are none).</summary>
        public readonly Dictionary<string, string> Names = new Dictionary<string, string>();

        /// <summary>The sides' captains, by id (their Teams' tactics name them; a Bot has none).</summary>
        public readonly HashSet<string> Captains = new HashSet<string>();

        MatchFrame previous;
        long lastSim = -1;
        readonly Dictionary<string, (long at, float power, float dir)> kicks = new Dictionary<string, (long, float, float)>();

        /// <summary>The snapshot of a frame, the one before it giving velocities and kicks.</summary>
        public StadiumSnapshot From(MatchFrame f)
        {
            // the frame's time, always on: its tick's, or 100 ms past the one before when the tick stands (the minute
            // before the kick-off, the half-time pause: the Players walk to their places while the clock waits), so no
            // frame is dropped as a repeat and the picture never stands while they move
            long simMs = f.Tick * 100L;
            if (previous != null && simMs <= lastSim) simMs = lastSim + 100;
            long sincePrevious = previous == null ? 0 : simMs - lastSim;
            lastSim = simMs;
            var s = new StadiumSnapshot
            {
                Version = f.Tick,
                SimMs = simMs,
                PlayingMs = f.ClockMs,
                BallX = f.Ball.X - HalfLength,
                BallY = f.Ball.Y - HalfWidth,
                BallZ = f.Ball.Z,
                BallHeightKnown = true,
                BallVx = f.Ball.Vx,
                BallVy = f.Ball.Vy,
                LaunchVx = f.Ball.Vx,
                LaunchVy = f.Ball.Vy,
                HasBall = true,
                ScoreA = f.HomeGoals,
                ScoreB = f.AwayGoals,
                Period = f.Phase == Phase.SecondHalf || (f.Phase == Phase.Finished) ? 2 : 1,
                PlayMode = PlayModeOf(f.Phase),
                NameA = HomeName,
                NameB = AwayName,
                PrimaryA = HomeColor,
                PrimaryB = AwayColor,
                SecondaryA = HomeTrim,
                SecondaryB = AwayTrim,
            };
            var kicker = Kicker(f);
            if (kicker != null)
                kicks[kicker] = (simMs, Speed(f.Ball.Vx, f.Ball.Vy), (float)Math.Atan2(f.Ball.Vy, f.Ball.Vx));
            foreach (var p in f.Players)
            {
                var before = previous?.Players.Find(q => q.PlayerId == p.PlayerId);
                float dt = sincePrevious * 0.001f;
                var b = new StadiumBody
                {
                    Id = p.PlayerId,
                    Side = p.Side == Side.Home ? "A" : "B",
                    // (its name where known; never its id, which the lab's ball-owner card would show)
                    Name = Names.TryGetValue(p.PlayerId, out var name) ? name : "",
                    DisplayName = name,
                    Number = p.ShirtNumber,
                    Keeper = p.Goalkeeper,
                    Captain = Captains.Contains(p.PlayerId),
                    Cautioned = p.Cautioned,
                    Bot = p.PlayerId.StartsWith("bot-", StringComparison.Ordinal),
                    X = p.X - HalfLength,
                    Y = p.Y - HalfWidth,
                    Facing = p.Heading,
                    // (no faster than a run: a jump beyond it is the referee placing it for a restart, P11 ADR-0286,
                    // standing where it lands; P11 todo 1.5.32)
                    Vx = Moved(before, p, dt) is (float vx, float) ? vx : 0,
                    Vy = Moved(before, p, dt) is (float, float vy) ? vy : 0,
                    Stamina = Stripped ? -1 : p.Stamina,
                    // its Condition, the blue bar under its Stamina (P11 ADR-0318); none carried, none shown
                    Condition = Stripped ? -1 : p.Condition,
                };
                // its call, a text cloud over its head (P11 ADR-0312)
                if (!string.IsNullOrEmpty(p.Call)) s.Sayings[p.PlayerId] = p.Call;
                if (kicks.TryGetValue(p.PlayerId, out var k))
                {
                    b.KickedAtMs = k.at;
                    b.KickPower = k.power;
                    b.KickDir = k.dir;
                }
                if (p.HasBall) s.LastTouchActor = p.PlayerId;
                s.Players.Add(b);
            }
            previous = f;
            return s;
        }

        /// <summary>Who kicked the ball since the frame before: the nearest within reach when it leapt away.</summary>
        string Kicker(MatchFrame f)
        {
            if (previous == null) return null;
            if (Speed(f.Ball.Vx, f.Ball.Vy) - Speed(previous.Ball.Vx, previous.Ball.Vy) < KickLeap) return null;
            string who = null;
            float best = KickReach;
            foreach (var p in previous.Players)
            {
                float d = (float)Math.Sqrt((p.X - previous.Ball.X) * (p.X - previous.Ball.X) + (p.Y - previous.Ball.Y) * (p.Y - previous.Ball.Y));
                if (d < best)
                {
                    best = d;
                    who = p.PlayerId;
                }
            }
            return who;
        }

        static float Speed(float vx, float vy) => (float)Math.Sqrt(vx * vx + vy * vy);

        /// <summary>No Player runs faster than this, m/s: a move beyond it between two frames is a placing.</summary>
        public const float FastestRun = 12f;

        /// <summary>A Player's velocity from its last frame to this one, or none where it had none or was placed.</summary>
        static (float, float)? Moved(PlayerFrame before, PlayerFrame now, float dt)
        {
            if (before == null || dt <= 0) return null;
            float vx = (now.X - before.X) / dt, vy = (now.Y - before.Y) / dt;
            return Speed(vx, vy) > FastestRun ? null : (vx, vy);
        }

        /// <summary>The play mode the viewer knows for a phase.</summary>
        public static string PlayModeOf(Phase p) => p switch
        {
            Phase.PreMatch => "before_kick_off",
            Phase.HalfTime => "half_time",
            Phase.Finished => "full_time",
            _ => "play_on",
        };

        /// <summary>Starts afresh (a replay moved).</summary>
        public void Reset()
        {
            previous = null;
            lastSim = -1;
            kicks.Clear();
        }
    }
}
