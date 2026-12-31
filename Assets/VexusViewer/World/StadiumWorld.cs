using System;
// What the Stadium Viewer draws of one World version of this engine (v6 Phase 3; ADR-0075 rules 3
// to 6): the ball, each player's place, facing and speed, the score, the period, the playing time,
// the play mode and the restart, and the sides' names. Read from the World only (UP10: the ball's
// place and every Actor's place, facing and acts come from the World), and interpolated between
// two versions (UP9: "Interpolate, measure first"). Meters on the engine's pitch: x along its
// length (the goals at ±half the length), y across it.
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Vexus.Viewer.World
{
    public struct StadiumBody
    {
        public string Id, Side, Name;
        /// <summary>Its `metadata.display_name`, the name the pointer on it shows (kam, 2026-12-12:
        /// "must show the name, the side (A/B) and the number of the player like a tooltip");
        /// null when the World carries none.</summary>
        public string DisplayName;
        /// <summary>Of a figure (not a player): its kind, `referee`, `assistant_referee`,
        /// `fourth_official` or `coach`.</summary>
        public string Kind;
        public int Number;
        public bool Keeper;
        /// <summary>P11's markers (ADR-0285): its side's captain, cautioned (a yellow card), a Bot's Player.</summary>
        public bool Captain, Cautioned, Bot;
        public float X, Y, Facing, Vx, Vy;
        /// <summary>Its stamina, 0 spent to 1 fresh (`fatigue.stamina` of `fatigue.stamina_max`);
        /// -1 when the World carries none (v6 Phase 4; kam, 2026-12-09: "show the stamina bar on
        /// top of their head").</summary>
        public float Stamina;
        /// <summary>Its Condition, 0 to 1 (P11 ADR-0318: the blue bar under its Stamina); -1 when none is carried.</summary>
        public float Condition;
        /// <summary>The hand sign it shows (an official's call, an assistant's flag; v6 Phase 4,
        /// "with their hand signs and flags as the World carries them"): its word while the
        /// World's hands carry it (`hand_sign.word` until `until_ms`), else null.</summary>
        public string Sign;
        /// <summary>Its last kick, tackle and cushion as the stats document's viewers' layer
        /// stamps them (`view.actors[id]`: `kicked_at_ms`, `kick_power`, `kick_dir`,
        /// `tackled_at_ms`, `tackle_dir`, `cushioned_at_ms`; UP8: the contacts come from what is
        /// carried); null when none.</summary>
        public long? KickedAtMs, TackledAtMs, CushionedAtMs;
        public float KickPower, KickDir, TackleDir;
        /// <summary>v6's stamps of the viewers' layer (UP27): its kick's kind as it left (`shot`,
        /// `pass`, `dribble`, `clearance`), when it lost the ball to a tackle, when the ball came
        /// off its body with no Action (a deflection), when it took the ball up for a throw-in.</summary>
        public string KickKind;
        public long? LostAtMs, DeflectedAtMs, ThrowSetupAtMs;
        /// <summary>The World's own: it holds the ball in its hands (the ball's `holder_actor_id`);
        /// it let the ball go from its hands, and whether a throw-in waited then (`MarkReleases`).</summary>
        public bool Holds;
        public long? ReleasedAtMs;
        public bool ReleasedThrowIn;
        /// <summary>P11's own (P11 ADR-0368): when it parried the ball, whether its tackle was a slide, where it looks
        /// (radians from +x) while it looks away from the ball, and the short word over it (how its tackle ended,
        /// "exhausted"); null or empty for none.</summary>
        public long? ParriedAtMs;
        // P11 can report a hand event without a preceding holder packet.
        public (float x, float y, float height, float vx, float vy)? HandMark;
        public bool Slid;
        /// <summary>It sits on the grass (after the final whistle, P11 ADR-0370).</summary>
        public bool Sitting;
        public float? Look;
        public string Tag;
        /// <summary>Its next kick as a later buffered version shows it (`WithKicksAhead`).</summary>
        public long? NextKickAtMs;
        public float NextKickPower, NextKickDir;
        public string NextKickKind;
        // These describe the delivery at launch, even after the ball has descended.
        public bool KickLofted, KickCorner, NextKickLofted, NextKickCorner, NextKnockOn;
        // Last reachable ball center before launch, in stadium coordinates.
        public (float x, float y, float height)? KickOrigin, NextKickOrigin;
        public (float x, float y, float facing)? NextKickStance;
    }

    public sealed class StadiumSnapshot
    {
        public long Version, SimMs;
        public float BallX, BallY, BallVx, BallVy;
        /// <summary>The ball's height (its center's), when the World has one (a World of three dimensions, 3D
        /// football: kam, 2026-12-18, 3DF37, "Option 2"); then it is drawn there, with no made-up arc.</summary>
        public float BallZ;
        public bool BallHeightKnown;
        /// <summary>The ball's velocity in the later of the two Worlds a sample sits between (its own
        /// in a World read alone): a kick's pace as the World has it after the kick, never blended
        /// with the pace before it (kam, 2026-12-10: "i didnt see the effect in the 3d viewer").</summary>
        public float LaunchVx, LaunchVy;
        public bool HasBall;
        public readonly List<StadiumBody> Players = new List<StadiumBody>();
        /// <summary>The World's other Actors (v6 Phase 4, UP11, kam: "Every Actor, from the start
        /// (Recommended)"): the referee, the assistant referees, the fourth official and the
        /// coaches, each at its place.</summary>
        public readonly List<StadiumBody> Figures = new List<StadiumBody>();
        /// <summary>What each Actor says now, by its id, for its cloud over its head (kam, 2026-12-17: "show
        /// what they say as clouds in the 3d view"): the word and what follows it, and whom it is said to when
        /// not to all; an Actor saying nothing has no entry.</summary>
        public readonly Dictionary<string, string> Sayings = new Dictionary<string, string>();
        public int ScoreA, ScoreB, Period = 1;
        public long PlayingMs;
        public string PlayMode = "", RestartMode, RestartTeam;
        /// <summary>What stopped play for the restart under way, as P11's frames name it (`foul`, `offside`,
        /// `second_touch`, `keeper_handling`, `keeper_holding`, `goal`, `ball_out`, `half`; P11 ADR-0368); null for none
        /// known.</summary>
        public string RestartCause;
        /// <summary>When play stopped for it (P11 ADR-0368); null for not known.</summary>
        public long? RestartStoppedMs;
        /// <summary>The referee's last call as the stats document's viewers' layer keeps it
        /// (`view.last_call`: its call, when), for its whistle (kam, 2026-12-12: "i didnt hear any
        /// whitles"; "Every referee whistle (Recommended)"); null for none.</summary>
        public string LastCall;
        public long? LastCallAtMs;
        public string NameA = "A", NameB = "B";
        /// <summary>v6 Phase 4 (UP12, kam: "Team's colours, stand-in faces (Recommended)"): each
        /// side's Team (its id, to read its crest) and its colors (`#RRGGBB`), as the World's
        /// group carries them; null when it carries none.</summary>
        public string TeamIdA, TeamIdB, PrimaryA, SecondaryA, PrimaryB, SecondaryB;
        /// <summary>The arena field the match is played on (`field.arena_field_id`), its ground's
        /// name read from it.</summary>
        public string FieldId;
        /// <summary>Each side's counts from the stats document (v6 Phase 4, UP13: "Its own score
        /// strip, radar, half-time and full-time panels fed from the World and the stats
        /// document"): `possession_ticks`, `shot`, `pass`, ... as the Sport's stats script counts
        /// them; empty without a stats document.</summary>
        public readonly Dictionary<string, int> StatsA = new Dictionary<string, int>(), StatsB = new Dictionary<string, int>();
        /// <summary>The ball's holder (in its hands), and the engine's last touch of the ball.</summary>
        public string BallHolder, LastTouchActor;
        public long? LastTouchAtMs;
        public float Length = 105f, Width = 68f;
    }

    public static class StadiumWorld
    {
        /// <summary>Whether a call of the referee's is heard as its whistle (kam, 2026-12-12: "Every
        /// referee whistle (Recommended)"): every call but a card, which is shown.</summary>
        public static bool WhistledCall(string call) =>
            !string.IsNullOrEmpty(call) && call != "yellow_card" && call != "red_card" && call != "play_on";

        /// <summary>One World version as the Stadium Viewer draws it. `stats` is the stats document
        /// beside it (its viewers' layer), or null.</summary>
        public static StadiumSnapshot Read(JObject world, JObject stats = null)
        {
            var s = new StadiumSnapshot
            {
                Version = (long?)At(world, "version") ?? 0,
                SimMs = (long?)At(At(world, "clock"), "sim_time_ms") ?? 0,
            };
            var field = At(At(world, "field"), "state");
            s.Length = (float?)At(field, "length") ?? s.Length;
            s.Width = (float?)At(field, "width") ?? s.Width;
            var records = At(world, "records");
            s.ScoreA = (int?)At(At(records, "score"), "A") ?? 0;
            s.ScoreB = (int?)At(At(records, "score"), "B") ?? 0;
            s.Period = (int?)At(records, "period") ?? 1;
            s.PlayMode = (string)At(records, "play_mode") ?? "";
            s.RestartMode = (string)At(At(records, "restart"), "mode");
            s.RestartTeam = (string)At(At(records, "restart"), "team");
            s.LastTouchActor = (string)At(At(records, "last_touch"), "actor");
            s.LastTouchAtMs = (long?)At(At(records, "last_touch"), "at_ms");
            var lastCall = At(At(stats, "view"), "last_call");
            s.LastCall = (string)At(lastCall, "call");
            s.LastCallAtMs = (long?)At(lastCall, "at_ms");

            foreach (var kv in SayingsAt(At(At(stats, "view"), "said"), s.SimMs)) s.Sayings[kv.Key] = kv.Value;

            s.FieldId = (string)At(At(world, "field"), "arena_field_id");
            foreach (var (side, into) in new[] { ("A", s.StatsA), ("B", s.StatsB) })
                if (At(stats, side) is JObject counts)
                    foreach (var kv in counts)
                        if (kv.Value.Type == JTokenType.Integer) into[kv.Key] = (int)kv.Value;
            var sides = new Dictionary<string, string>();
            foreach (var g in At(world, "groups") as JArray ?? new JArray())
            {
                var side = (string)At(At(g, "state"), "side");
                if (side == null) continue;
                sides[(string)At(g, "group_id") ?? ""] = side;
                var meta = At(g, "metadata");
                var colors = At(meta, "colors");
                if (side == "A")
                {
                    s.TeamIdA = (string)At(meta, "id");
                    s.PrimaryA = (string)At(colors, "primary"); s.SecondaryA = (string)At(colors, "secondary");
                }
                else if (side == "B")
                {
                    s.TeamIdB = (string)At(meta, "id");
                    s.PrimaryB = (string)At(colors, "primary"); s.SecondaryB = (string)At(colors, "secondary");
                }
                var name = (string)At(meta, "short_name") ?? (string)At(meta, "display_name");
                if (name == null) continue;
                if (side == "A") s.NameA = name; else if (side == "B") s.NameB = name;
            }

            foreach (var o in At(world, "objects") as JArray ?? new JArray())
            {
                var template = (string)At(o, "object_template");
                if (template == "ball" || (string)At(At(o, "state"), "kind") == "ball")
                {
                    var t = At(At(o, "body"), "t") as JArray;
                    var v = At(At(o, "body"), "v") as JArray;
                    if (t == null || t.Count < 2) continue;
                    s.HasBall = true;
                    s.BallX = (float)t[0]; s.BallY = (float)t[1];
                    if (t.Count >= 3) { s.BallZ = (float)t[2]; s.BallHeightKnown = true; }
                    s.BallVx = v != null && v.Count >= 2 ? (float)v[0] : 0f;
                    s.BallVy = v != null && v.Count >= 2 ? (float)v[1] : 0f;
                    s.LaunchVx = s.BallVx; s.LaunchVy = s.BallVy;
                    s.BallHolder = (string)At(o, "holder_actor_id");
                }
                // the playing time: 2D football's watch, futsal's clock (each Sport's chronometer
                // Object, ADR-0050)
                else if (template == "watch" || template == "clock")
                    s.PlayingMs = (long?)At(At(o, "state"), "clock_ms") ?? s.PlayingMs;
            }

            var viewActors = At(At(stats, "view"), "actors");
            foreach (var a in At(world, "actors") as JArray ?? new JArray())
            {
                if (!(At(a, "kinds") is JArray kinds)) continue;
                if (!Has(kinds, "player"))
                {
                    var ft = At(At(a, "body"), "t") as JArray;
                    string kind = kinds.Count > 0 ? (string)kinds[0] : null;
                    if (ft == null || ft.Count < 2 || !FigureKinds.Contains(kind)) continue;
                    var fv = At(At(a, "body"), "v") as JArray;
                    var fg = (string)At(a, "group_id") ?? "";
                    s.Figures.Add(new StadiumBody
                    {
                        Id = (string)At(a, "actor_id") ?? "",
                        Kind = kind,
                        Side = sides.TryGetValue(fg, out var fsd) ? fsd : null,
                        Name = (string)At(At(a, "metadata"), "last_name") ?? (string)At(At(a, "metadata"), "display_name"),
                        DisplayName = (string)At(At(a, "metadata"), "display_name"),
                        X = (float)ft[0], Y = (float)ft[1],
                        Facing = (float?)At(At(a, "body"), "r") ?? 0f,
                        Vx = fv != null && fv.Count >= 2 ? (float)fv[0] : 0f,
                        Vy = fv != null && fv.Count >= 2 ? (float)fv[1] : 0f,
                        // (the officials' and coaches' stamina too: kam, 2026-12-09, "also show
                        // stamina for referee and others")
                        Stamina = StaminaOf(a),
                        Condition = -1,
                        Sign = SignOf(a, s.SimMs),
                    });
                    continue;
                }
                var shirt = At(At(a, "state"), "shirt");
                var t = At(At(a, "body"), "t") as JArray;
                if (t == null || t.Count < 2) continue;
                var v = At(At(a, "body"), "v") as JArray;
                var group = (string)At(a, "group_id") ?? "";
                s.Players.Add(new StadiumBody
                {
                    Id = (string)At(a, "actor_id") ?? "",
                    Side = (string)At(shirt, "side") ?? (sides.TryGetValue(group, out var sd) ? sd : null),
                    Number = (int?)At(shirt, "number") ?? (int?)At(At(a, "state"), "number") ?? 0,
                    Keeper = (bool?)At(shirt, "goalkeeper") ?? (bool?)At(At(a, "state"), "goalkeeper") ?? false,
                    Name = (string)At(At(a, "metadata"), "last_name") ?? (string)At(At(a, "metadata"), "display_name"),
                    DisplayName = (string)At(At(a, "metadata"), "display_name"),
                    X = (float)t[0], Y = (float)t[1],
                    Facing = (float?)At(At(a, "body"), "r") ?? 0f,
                    Vx = v != null && v.Count >= 2 ? (float)v[0] : 0f,
                    Vy = v != null && v.Count >= 2 ? (float)v[1] : 0f,
                    Stamina = StaminaOf(a),
                    Condition = -1,
                    KickedAtMs = (long?)At(At(viewActors, (string)At(a, "actor_id") ?? ""), "kicked_at_ms"),
                    KickPower = (float?)At(At(viewActors, (string)At(a, "actor_id") ?? ""), "kick_power") ?? 0f,
                    KickDir = (float?)At(At(viewActors, (string)At(a, "actor_id") ?? ""), "kick_dir") ?? 0f,
                    TackledAtMs = (long?)At(At(viewActors, (string)At(a, "actor_id") ?? ""), "tackled_at_ms"),
                    TackleDir = (float?)At(At(viewActors, (string)At(a, "actor_id") ?? ""), "tackle_dir") ?? 0f,
                    CushionedAtMs = (long?)At(At(viewActors, (string)At(a, "actor_id") ?? ""), "cushioned_at_ms"),
                    KickKind = (string)At(At(viewActors, (string)At(a, "actor_id") ?? ""), "kick_kind"),
                    LostAtMs = (long?)At(At(viewActors, (string)At(a, "actor_id") ?? ""), "lost_at_ms"),
                    DeflectedAtMs = (long?)At(At(viewActors, (string)At(a, "actor_id") ?? ""), "deflected_at_ms"),
                    ThrowSetupAtMs = (long?)At(At(viewActors, (string)At(a, "actor_id") ?? ""), "throw_setup_at_ms"),
                });
            }
            for (int i = 0; i < s.Players.Count; i++)
                if (s.Players[i].Id == s.BallHolder) { var p = s.Players[i]; p.Holds = true; s.Players[i] = p; }
            return s;
        }

        /// <summary>The hand releases between two versions as they arrive (the World keeps none):
        /// the one that held the ball in `prev` and holds it no more in `next` let it go at
        /// `next`'s time, a throw-in if one waited in `prev`; and each player's last release carried
        /// on.</summary>
        public static void MarkReleases(StadiumSnapshot prev, StadiumSnapshot next)
        {
            if (prev == null) return;
            var before = new Dictionary<string, StadiumBody>();
            foreach (var p in prev.Players) before[p.Id] = p;
            for (int i = 0; i < next.Players.Count; i++)
            {
                var p = next.Players[i];
                if (!before.TryGetValue(p.Id, out var q)) continue;
                if (p.ReleasedAtMs.HasValue && p.HandMark.HasValue) continue;
                if (q.Holds && !p.Holds)
                {
                    p.ReleasedAtMs = next.SimMs;
                    p.ReleasedThrowIn = prev.RestartMode == "throw_in" && prev.PlayMode != "play_on";
                }
                else { p.ReleasedAtMs = q.ReleasedAtMs; p.ReleasedThrowIn = q.ReleasedThrowIn; }
                next.Players[i] = p;
            }
        }

        /// <summary>A key of an object, or null for anything else (a JSON null, a value, nothing):
        /// a World carries nulls (a restart, a metadata, a shirt) where an object may be.</summary>
        static JToken At(JToken t, string key) => t is JObject o ? o[key] : null;

        static bool Has(JArray a, string value)
        {
            foreach (var x in a) if ((string)x == value) return true;
            return false;
        }

        /// <summary>How long a saying's cloud stays when the saying names no hold (ms).</summary>
        public const long SayingShownMs = 3000;

        /// <summary>What each Actor says at `simMs`, by its id, from the stats document's viewers' layer
        /// (`view.said`: each saying its `actor`, `command`, `args`, `to`, `at_ms`, `hold_ms`, `leg`): a saying
        /// is shown from when it is said for its hold; of two of one Actor the later; an answer's third leg
        /// and a bare COPY are left out, as in the 2D view. Its words: the command, what follows it, and
        /// "→ whom" when not said to all.</summary>
        public static Dictionary<string, string> SayingsAt(JToken said, long simMs)
        {
            var now = new Dictionary<string, string>();
            var since = new Dictionary<string, long>();
            if (!(said is JArray sayings)) return now;
            foreach (var saying in sayings)
            {
                string actor = (string)At(saying, "actor"), command = (string)At(saying, "command");
                if (string.IsNullOrEmpty(actor) || string.IsNullOrEmpty(command)) continue;
                long? leg = (long?)At(saying, "leg");
                if (leg is long l ? l > 2 : command == "COPY") continue;
                long at = (long?)At(saying, "at_ms") ?? 0, hold = (long?)At(saying, "hold_ms") ?? SayingShownMs;
                if (simMs < at || simMs > at + hold) continue;
                if (since.TryGetValue(actor, out long before) && before > at) continue;
                var args = At(saying, "args");
                string follows = args is JArray list ? string.Join(", ", list.Values<string>()) : (string)args ?? "";
                string to = (string)At(saying, "to") ?? "";
                string words = command.Replace('_', ' ');
                if (follows.Length > 0) words += " " + follows.Replace(",", ", ").Replace(",  ", ", ");
                if (to.Length > 0 && !string.Equals(to, "ALL", StringComparison.OrdinalIgnoreCase)) words += " → " + to;
                now[actor] = words;
                since[actor] = at;
            }
            return now;
        }

        /// <summary>The snapshot between two versions at simulated time `simMs`: places, the ball and
        /// facings interpolated, the rest the earlier version's (UP9). A player in one version only
        /// is drawn where that version has it.</summary>
        public static StadiumSnapshot Between(StadiumSnapshot a, StadiumSnapshot b, long simMs)
        {
            if (b == null || b.SimMs <= a.SimMs) return a;
            return new Interpolator().Sample(a, b, simMs);
        }

        /// <summary>One scratch pose per playback. Consume it before the next sample.
        /// The buffered input snapshots belong to the stream and are never overwritten.</summary>
        public sealed class Interpolator
        {
            readonly StadiumSnapshot s = new StadiumSnapshot();
            readonly Dictionary<string, StadiumBody> later = new(24);
            readonly Dictionary<string, StadiumBody> laterFigures = new(8);

            public StadiumSnapshot Sample(StadiumSnapshot a, StadiumSnapshot b, long simMs)
            {
                b ??= a;
                float t = b.SimMs <= a.SimMs ? 0f : Math.Clamp((float)(simMs - a.SimMs) / (b.SimMs - a.SimMs), 0f, 1f);
                s.Players.Clear();
                s.Figures.Clear();
                s.Sayings.Clear();
                s.StatsA.Clear();
                s.StatsB.Clear();
                later.Clear();
                laterFigures.Clear();
                s.RestartCause = a.RestartCause;
                s.RestartStoppedMs = a.RestartStoppedMs;
                s.Version = a.Version;
                s.SimMs = simMs;
                s.HasBall = a.HasBall || b.HasBall;
                s.BallX = Lerp(a.BallX, b.BallX, t);
                s.BallY = Lerp(a.BallY, b.BallY, t);
                s.BallZ = Lerp(a.BallZ, b.BallZ, t);
                s.BallHeightKnown = a.BallHeightKnown && b.BallHeightKnown;
                s.BallVx = Lerp(a.BallVx, b.BallVx, t);
                s.BallVy = Lerp(a.BallVy, b.BallVy, t);
                s.LaunchVx = b.LaunchVx;
                s.LaunchVy = b.LaunchVy;
                s.ScoreA = a.ScoreA;
                s.ScoreB = a.ScoreB;
                s.Period = a.Period;
                s.PlayingMs = a.PlayingMs + (long)((b.PlayingMs - a.PlayingMs) * t);
                s.PlayMode = a.PlayMode;
                s.RestartMode = a.RestartMode;
                s.RestartTeam = a.RestartTeam;
                s.BallHolder = a.BallHolder;
                s.LastTouchActor = b.LastTouchActor;
                s.LastTouchAtMs = b.LastTouchAtMs;
                s.LastCall = a.LastCall;
                s.LastCallAtMs = a.LastCallAtMs;
                s.NameA = a.NameA;
                s.NameB = a.NameB;
                s.Length = a.Length;
                s.Width = a.Width;
                s.FieldId = a.FieldId;
                s.TeamIdA = a.TeamIdA;
                s.TeamIdB = a.TeamIdB;
                s.PrimaryA = a.PrimaryA;
                s.SecondaryA = a.SecondaryA;
                s.PrimaryB = a.PrimaryB;
                s.SecondaryB = a.SecondaryB;
                foreach (var kv in a.Sayings) s.Sayings[kv.Key] = kv.Value;
                foreach (var kv in a.StatsA) s.StatsA[kv.Key] = kv.Value;
                foreach (var kv in a.StatsB) s.StatsB[kv.Key] = kv.Value;
                foreach (var p in b.Players) later[p.Id] = p;
                foreach (var p in a.Players)
                {
                    if (!later.TryGetValue(p.Id, out var q)) { s.Players.Add(p); continue; }
                    var m = p;
                    // (a contact is a time: the later version's facts, each read against the
                    // sample's time, a kick still to come included)
                    m.KickedAtMs = q.KickedAtMs; m.KickPower = q.KickPower; m.KickDir = q.KickDir;
                    m.TackledAtMs = q.TackledAtMs; m.TackleDir = q.TackleDir; m.CushionedAtMs = q.CushionedAtMs;
                    // A punt starts at the last reachable ball position. The
                    // preceding holder flag must not hide that first kick sample.
                    if (p.Holds && !q.Holds && q.KickKind == "punt" &&
                        q.KickedAtMs >= a.SimMs && q.KickedAtMs <= simMs)
                    {
                        m.Holds = false;
                        if (s.BallHolder == p.Id) s.BallHolder = null;
                    }
                    m.KickOrigin = q.KickOrigin; m.KickLofted = q.KickLofted; m.KickCorner = q.KickCorner;
                    m.KickKind = q.KickKind; m.LostAtMs = q.LostAtMs; m.DeflectedAtMs = q.DeflectedAtMs;
                    m.ThrowSetupAtMs = q.ThrowSetupAtMs; m.ReleasedAtMs = q.ReleasedAtMs; m.ReleasedThrowIn = q.ReleasedThrowIn;
                    m.X = Lerp(p.X, q.X, t); m.Y = Lerp(p.Y, q.Y, t);
                    m.Vx = Lerp(p.Vx, q.Vx, t); m.Vy = Lerp(p.Vy, q.Vy, t);
                    m.Facing = LerpAngle(p.Facing, q.Facing, t);
                    m.Stamina = p.Stamina < 0f || q.Stamina < 0f ? q.Stamina : Lerp(p.Stamina, q.Stamina, t);
                    m.Condition = p.Condition < 0f || q.Condition < 0f ? q.Condition : Lerp(p.Condition, q.Condition, t);
                    s.Players.Add(m);
                }
                foreach (var f in b.Figures) laterFigures[f.Id] = f;
                foreach (var f in a.Figures)
                {
                    if (!laterFigures.TryGetValue(f.Id, out var g)) { s.Figures.Add(f); continue; }
                    var m = f;
                    m.X = Lerp(f.X, g.X, t); m.Y = Lerp(f.Y, g.Y, t);
                    m.Vx = Lerp(f.Vx, g.Vx, t); m.Vy = Lerp(f.Vy, g.Vy, t);
                    m.Facing = LerpAngle(f.Facing, g.Facing, t);
                    m.Stamina = f.Stamina < 0f || g.Stamina < 0f ? g.Stamina : Lerp(f.Stamina, g.Stamina, t);
                    m.Sign = f.Sign ?? g.Sign;
                    s.Figures.Add(m);
                }
                return s;
            }
        }

        /// <summary>The ball's height for the eye (v6 Phase 4, UP28; kam, 2026-12-08: "Bounded, with
        /// a switch (Recommended)"): only a ball that left a kick or a throw at this pace or more
        /// rises (m/s; the builder's figure, shown to kam: dribbles and short passes stay on the
        /// grass; the ball's own top speed is 35).</summary>
        public const float FastBallMs = 14f;
        const float Gravity = 9.81f;

        /// <summary>How long a fast ball's arc lasts (s) by its pace: a tenth of it, half a second
        /// to 2.2 s (an apex of 0.3 m to 6 m).</summary>
        public static float FlightTime(float pace) => Math.Max(.5f, Math.Min(2.2f, pace * .1f));

        /// <summary>The height (m) `elapsed` seconds into an arc lasting `flight`: none before it,
        /// none after it, its top half way.</summary>
        public static float Lift(float elapsed, float flight) =>
            elapsed <= 0f || elapsed >= flight ? 0f : .5f * Gravity * elapsed * (flight - elapsed);

        /// <summary>A fast ball's arc (s) `elapsed` seconds after it left `by`'s kick or throw: its
        /// length by the pace the World gave it (`LaunchVx`, `LaunchVy`), landing before any body on
        /// its line or the goal line; none for a ball slower than `FastBallMs`.</summary>
        public static float FlightOf(StadiumSnapshot s, string by, float elapsed)
        {
            float pace = (float)Math.Sqrt(s.LaunchVx * s.LaunchVx + s.LaunchVy * s.LaunchVy);
            return pace < FastBallMs ? 0f : Math.Min(FlightTime(pace), elapsed + TimeToObstruction(s, by));
        }

        /// <summary>How long (s) until the ball, at its place in `s` and the pace the World gave it, comes within a meter
        /// of a body other than `except` on its line ahead, or crosses a goal line; infinity when
        /// neither: the arc lands before it (UP28: "Down on the ground before the ball reaches any
        /// body on its line or the goal line").</summary>
        public static float TimeToObstruction(StadiumSnapshot s, string except)
        {
            float speed = (float)Math.Sqrt(s.LaunchVx * s.LaunchVx + s.LaunchVy * s.LaunchVy);
            if (speed < 1e-3f) return 0f;
            float best = float.PositiveInfinity;
            float dx = s.LaunchVx / speed, dy = s.LaunchVy / speed;
            foreach (var p in s.Players)
            {
                if (p.Id == except) continue;
                float rx = p.X - s.BallX, ry = p.Y - s.BallY;
                float along = rx * dx + ry * dy;
                if (along <= 0f) continue;
                float off = Math.Abs(rx * dy - ry * dx);
                if (off <= 1f) best = Math.Min(best, (along - (float)Math.Sqrt(Math.Max(0f, 1f - off * off))) / speed);
            }
            float half = s.Length * .5f;
            if (Math.Abs(s.LaunchVx) > 1e-3f)
            {
                float line = s.LaunchVx > 0 ? half : -half;
                float t = (line - s.BallX) / s.LaunchVx;
                if (t > 0f) best = Math.Min(best, t);
            }
            return Math.Max(0f, best);
        }

        /// <summary>The hand sign an Actor's hands carry at `simMs`, or null.</summary>
        public static string SignOf(JToken actor, long simMs)
        {
            foreach (var w in At(actor, "wearables") as JArray ?? new JArray())
            {
                var sign = At(At(w, "state"), "hand_sign");
                if (sign == null || sign.Type != JTokenType.Object) continue;
                long until = (long?)At(sign, "until_ms") ?? 0;
                var word = (string)At(sign, "word");
                if (word != null && until > simMs) return word;
            }
            return null;
        }

        /// <summary>An Actor's stamina, 0 to 1, or -1 when its World carries none.</summary>
        public static float StaminaOf(JToken actor)
        {
            var f = At(actor, "fatigue");
            float? now = (float?)At(f, "stamina"), max = (float?)At(f, "stamina_max");
            if (now == null || max == null || max <= 0f) return -1f;
            return Math.Max(0f, Math.Min(1f, now.Value / max.Value));
        }

        /// <summary>The kinds of figure drawn beside the players.</summary>
        public static readonly HashSet<string> FigureKinds = new HashSet<string> { "referee", "assistant_referee", "fourth_official", "coach" };

        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        /// <summary>What a player's contact is at `simMs`, as the stadium draws it: a tackle, a
        /// kick (a dribble's tap below `TapPower`), a cushion, each for `ContactSeconds` after it,
        /// or none; and the kick still to come within `AheadSeconds` (the versions buffered ahead
        /// show it: UP9's delay is what lets the wind-up be drawn before the ball leaves).</summary>
        public static (string kind, float age, float dir) ContactOf(StadiumBody p, long simMs)
        {
            float Age(long? at) => at is long ms ? (simMs - ms) / 1000f : float.NaN;
            bool Fresh(float age) => age >= 0f && age <= ContactSeconds;
            float tackle = Age(p.TackledAtMs), kick = Age(p.KickedAtMs), cushion = Age(p.CushionedAtMs), parry = Age(p.ParriedAtMs);
            float deflect = Age(p.DeflectedAtMs), release = Age(p.ReleasedAtMs), setup = Age(p.ThrowSetupAtMs);
            // the ball in its hands: held, a throw-in's set-up while it waits to be taken
            if (p.Holds) return (setup >= 0f ? "throw_setup" : "hold", setup >= 0f ? setup : 0f, p.Facing);
            if (Fresh(tackle)) return (p.Slid ? "slide" : "tackle", tackle, p.TackleDir);
            if (Fresh(parry)) return ("parry", parry, p.KickDir);
            // The loss of hand possession also generates a generic release on
            // a punt. Keep the stamped kick through its follow-through.
            if (Fresh(kick) && p.KickKind == "punt" && (!Fresh(release) || kick <= release + .11f))
                return ("kick", kick, p.KickDir);
            if (Fresh(release)) return (p.ReleasedThrowIn ? "throw_in" : "hand_release", release, p.Facing);
            if (Fresh(kick)) return (KickKindOf(p.KickKind, p.KickPower), kick, p.KickDir);
            if (Fresh(deflect)) return ("deflection", deflect, p.Facing);
            if (Fresh(cushion)) return ("cushion", cushion, p.Facing);
            return (null, -1f, 0f);
        }

        /// <summary>How a kick is drawn: a shot, a dribble's tap, else a release of the foot (a
        /// pass, a clearance); a kick with no kind stamped (a World before v6), a tap below
        /// `TapPower`.</summary>
        public static string KickKindOf(string kind, float power) => kind switch
        {
            "shot" => "shot",
            "dribble" => "tap",
            "header" => "header",
            "punt" => "kick",
            "pass" or "clearance" => "kick",
            _ => power < TapPower ? "tap" : "kick",
        };

        /// <summary>Whether it lost the ball to a tackle within `ContactSeconds` of `simMs`, and
        /// how long ago; else a negative.</summary>
        public static float LostAgo(StadiumBody p, long simMs)
        {
            if (!(p.LostAtMs is long ms)) return -1f;
            float age = (simMs - ms) / 1000f;
            return age >= 0f && age <= ContactSeconds ? age : -1f;
        }

        /// <summary>A kick of the player's still to come within `AheadSeconds` of `simMs`: the
        /// seconds to it, else a negative.</summary>
        public static float KickIn(StadiumBody p, long simMs)
        {
            if (!(p.NextKickAtMs is long ms) || ms <= simMs) return -1f;
            float inS = (ms - simMs) / 1000f;
            return inS <= AheadSeconds ? inS : -1f;
        }

        /// <summary>The snapshot with each player's next kick after `s.SimMs` as `ahead` (a later
        /// buffered version) shows it.</summary>
        public static StadiumSnapshot WithKicksAhead(StadiumSnapshot s, StadiumSnapshot ahead)
        {
            if (ahead == null) return s;
            var later = new Dictionary<string, StadiumBody>();
            foreach (var p in ahead.Players) later[p.Id] = p;
            for (int i = 0; i < s.Players.Count; i++)
            {
                var p = s.Players[i];
                if (later.TryGetValue(p.Id, out var q) && q.KickedAtMs is long k && k > s.SimMs)
                {
                    p.NextKickAtMs = k; p.NextKickPower = q.KickPower; p.NextKickDir = q.KickDir; p.NextKickKind = q.KickKind;
                    s.Players[i] = p;
                }
            }
            return s;
        }

        /// <summary>The match's own pace (kam, 2026-12-08: "Play at the match's own pace
        /// (Recommended)"): match milliseconds per real millisecond over the versions' arrivals
        /// (match time, real time in seconds), oldest first; 1 with fewer than two, held between
        /// a tenth and twice real time.</summary>
        public static double Pace(IReadOnlyList<(long simMs, double realSeconds)> arrivals)
        {
            if (arrivals == null || arrivals.Count < 2) return 1.0;
            var first = arrivals[0];
            var last = arrivals[arrivals.Count - 1];
            double real = (last.realSeconds - first.realSeconds) * 1000.0;
            if (real <= 0) return 1.0;
            double pace = (last.simMs - first.simMs) / real;
            return pace < .1 ? .1 : pace > 2.0 ? 2.0 : pace;
        }

        /// <summary>How long a contact is drawn after it (vexus-player's 0.61 s).</summary>
        public const float ContactSeconds = .61f;
        /// <summary>How far ahead a kick is known for its wind-up.</summary>
        public const float AheadSeconds = 1f;
        /// <summary>A kick below this pace of the ball's top speed is a dribble's tap (the stats
        /// layer's `kick_power`).</summary>
        public const float TapPower = .15f;

        static float LerpAngle(float a, float b, float t)
        {
            const float Tau = 6.2831855f;
            float d = (b - a) % Tau;
            if (d > Tau / 2) d -= Tau; else if (d < -Tau / 2) d += Tau;
            return a + d * t;
        }
    }
}
