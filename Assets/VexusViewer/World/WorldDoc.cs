// The engine's World document as the viewer reads it (the same JSON the Match Viewer draws:
// packages/match_view): the field, the Actors and their shirts, the ball, the play mode, clock,
// score and fouls, the referee's calls. A Sensible World (a player's viewpoint) reads the same way.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Vexus.Viewer.World
{
    public sealed class ActorView
    {
        public string Id, GroupId, Kind, Side;
        public int Number;
        public bool Bench, Keeper, Referee, Coach, Self;
        public Vector2 Pos;
        public float Facing; // radians
        public double Stamina = -1;
    }

    public sealed class Call
    {
        public string Name;
        public long Version;
        /// <summary>Its time (kam, 2026-11-16: "next to the world version, also include the time
        /// relative to the ticks and the match"): the simulated time and the match clock; null when not known.</summary>
        public long? SimMs, Period, ClockMs;

        /// <summary>A time stamp {sim_time_ms, period, clock_ms} (competsvc's `/calls` `when`).</summary>
        public Call Stamped(JToken when)
        {
            SimMs = (long?)when?["sim_time_ms"]; Period = (long?)when?["period"]; ClockMs = (long?)when?["clock_ms"];
            return this;
        }

        /// <summary>"P2 04:37 · 581.3 s · v5813"</summary>
        public string Stamp
        {
            get
            {
                var parts = new List<string>();
                if (ClockMs is long ms) parts.Add($"{WorldDoc.PeriodName((int)(Period ?? 1))} {ms / 60000:00}:{ms / 1000 % 60:00}");
                if (SimMs is long sim) parts.Add((sim / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s");
                parts.Add($"v{Version}");
                return string.Join(" · ", parts);
            }
        }
    }

    public sealed class WorldDoc
    {
        /// <summary>A period by its usual name (kam, 2026-11-16: "use 1st Half, 2nd Half").</summary>
        public static string PeriodName(int period) => period switch
        {
            2 => "2nd Half",
            3 => "Extra time 1st",
            4 => "Extra time 2nd",
            _ => "1st Half",
        };

        public readonly JObject Doc;
        public WorldDoc(string json) : this(JObject.Parse(json)) { }
        public WorldDoc(JObject doc) { Doc = doc; }

        public long Version => (long?)Doc["version"] ?? 0;
        public long SimTimeMs => (long?)Doc["clock"]?["sim_time_ms"] ?? 0;
        JObject Rules => Doc["rules"] as JObject ?? new JObject();
        /// <summary>The stats document's viewers' layer (kam, 2026-11-22, BB151: "Stats script"): what the
        /// Sport kept only for the viewers, derived by its stats script under `view`; null for a World
        /// recorded before, or one shown without its stats document.</summary>
        JObject ViewLayer => Doc["stats"]?["view"] as JObject;
        /// <summary>A fact of the viewers' layer (BB151), else the rules' own (a World recorded before).</summary>
        JToken View(string key) => ViewLayer != null ? ViewLayer[key] : Rules[key];
        /// <summary>The pitch-side ads: the Sport's presentation beside the World (BB151), else the field's
        /// spec (a World recorded before).</summary>
        public JObject Ads => Doc["presentation"]?["ads"] as JObject ?? FieldState["ads"] as JObject;
        JObject FieldState => Doc["field"]?["state"] as JObject ?? new JObject();

        public float Length => (float?)FieldState["length"] ?? 40f;
        public float Width => (float?)FieldState["width"] ?? 20f;
        public float GoalWidth => (float?)FieldState["goal_width"] ?? 3f;
        public float PenaltyRadius => (float?)FieldState["penalty_area_radius"] ?? 6f;
        public float CentreCircle => (float?)FieldState["centre_circle_m"] ?? 3f;
        public bool IsPitch => Doc["field"]?["state"]?["length"] != null;

        // (the play mode is the engine's record, apart from the Sport's rules: ADR-0050)
        public string PlayMode => (string)Doc["records"]?["play_mode"] ?? "";
        // (the period is the engine's record; the playing time the chronometer's own, the clock
        // Object's state: ADR-0050)
        public int Period => (int?)Doc["records"]?["period"] ?? 1;
        public long ClockMs
        {
            get
            {
                foreach (var o in (Doc["objects"] as JArray) ?? new JArray())
                    if ((string)o["object_template"] == "clock") return (long?)o["state"]?["clock_ms"] ?? 0;
                return 0;
            }
        }
        // (the score is the engine's record, apart from the Sport's rules: ADR-0050)
        public int Score(string side) => (int?)Doc["records"]?["score"]?[side] ?? 0;
        public int Fouls(string side) => (int?)Doc["records"]?["fouls"]?[side] ?? 0;
        public string Owner => (string)Rules["ball_owner"];   // the one with the ball at its feet (kam, 2026-11-16)
        public string Clock { get { var s = ClockMs / 1000; return $"{s / 60:00}:{s % 60:00}"; } }

        /// <summary>Each Group's side by its id (from its state), and its Team id.</summary>
        public Dictionary<string, (string side, string team)> Groups()
        {
            var d = new Dictionary<string, (string, string)>();
            foreach (var g in Doc["groups"] as JArray ?? new JArray())
                d[(string)g["group_id"] ?? ""] = ((string)g["state"]?["side"] ?? "", (string)g["team_id"] ?? "");
            return d;
        }

        public List<ActorView> Actors()
        {
            var groups = Groups();
            var list = new List<ActorView>();
            foreach (var a in Doc["actors"] as JArray ?? new JArray())
            {
                var kinds = a["kinds"] as JArray;
                var kind = kinds != null && kinds.Count > 0 ? (string)kinds[0] : "";
                var t = a["body"]?["t"] as JArray;
                var st = a["state"] as JObject ?? new JObject();
                groups.TryGetValue((string)a["group_id"] ?? "", out var g);
                list.Add(new ActorView
                {
                    Id = (string)a["actor_id"],
                    GroupId = (string)a["group_id"],
                    Kind = kind,
                    Side = (string)st["shirt"]?["side"] ?? g.side ?? "",
                    Number = (int?)st["number"] ?? 0,
                    Bench = (bool?)st["bench"] ?? false,
                    // the goalkeeper a fact on the player (BB146); an older recording's kind
                    Keeper = ((bool?)st["goalkeeper"] ?? false) || kind == "goalkeeper",
                    Referee = kind == "referee",
                    Coach = kind == "coach",
                    Self = (bool?)st["self"] ?? false,
                    Pos = t != null && t.Count >= 2 ? new Vector2((float)t[0], (float)t[1]) : Vector2.zero,
                    Facing = (float?)a["body"]?["r"] ?? 0f,
                    Stamina = (double?)a["fatigue"]?["stamina"] ?? -1,
                });
            }
            return list;
        }

        public Vector2? Ball()
        {
            var id = (string)Rules["ball"];
            foreach (var o in Doc["objects"] as JArray ?? new JArray())
            {
                var isBall = (string)o["object_instance_id"] == id || (string)o["state"]?["kind"] == "ball" || (string)o["object_template"] == "ball";
                var t = o["body"]?["t"] as JArray;
                if (isBall && t != null && t.Count >= 2) return new Vector2((float)t[0], (float)t[1]);
            }
            return null;
        }

        /// <summary>The referee's calls in this World (sound carriers with a call in the payload).</summary>
        public List<Call> Calls()
        {
            var r = new List<Call>();
            foreach (var c in Doc["carriers"] as JArray ?? new JArray())
            {
                var call = (string)c["payload"]?["call"];
                if (call != null) r.Add(new Call { Name = call, Version = (long?)c["emitted_version"] ?? 0 }.Stamped(new JObject
                {
                    ["sim_time_ms"] = Doc["clock"]?["sim_time_ms"],
                    ["period"] = Period,
                    ["clock_ms"] = ClockMs,
                }));
            }
            return r;
        }

        /// <summary>The countdown the live page shows: the kick-off hold, the half-time, a timeout.</summary>
        public (string what, int secs)? Countdown()
        {
            var mode = PlayMode;
            long now = SimTimeMs;
            long? at = mode == "before_kick_off" ? (long?)Rules["kick_off_at_ms"] : (long?)View("resume_at_ms");
            if (at == null || at <= now) return null;
            string what = mode switch
            {
                "before_kick_off" => "Kick-off",
                "half_time" => "Second half",
                "timeout" => "Play resumes",
                "video_support" => "Decision",
                "kick_off" => "Kick-off",
                "period_end" => "Next period",
                _ => null,
            };
            if (what == null) return null;
            return (what, (int)Math.Ceiling((at.Value - now) / 1000.0));
        }

        /// <summary>Why play waits, under the countdown (kam, 2026-11-16), else null.</summary>
        public string CountdownReason()
        {
            switch (PlayMode)
            {
                case "timeout":
                    var by = (string)Rules["timeout_by"];
                    return by == null ? "Timeout" : $"Timeout requested by {by}'s coach";
                case "kick_off": return "The players take their places for the kick-off";
                case "video_support":
                    var vsBy = (string)Rules["video_support"]?["by"];
                    return vsBy == null ? "Video Support review" : $"Challenged by {vsBy}'s coach";
                case "half_time": return "Half-time break";
                case "period_end": return "Break between periods";
                case "before_kick_off": return "The players take their places";
            }
            return null;
        }

        /// <summary>The side that scored in the last three seconds of the match's time, else null.</summary>
        public string Celebration()
        {
            var g = Rules["last_goal"] as JObject;
            if (g == null) return null;
            long at = (long?)g["at_ms"] ?? long.MinValue / 2;
            return SimTimeMs - at < 3000 ? (string)g["team"] : null;
        }

        /// <summary>The referee's last call, abbreviated, while it is fresh (three seconds), else null.</summary>
        public string FreshCall()
        {
            var c = View("last_call") as JObject;
            if (c == null) return null;
            long at = (long?)c["at_ms"] ?? long.MinValue / 2;
            if (SimTimeMs - at >= 3000) return null;
            return CallText((string)c["call"], (string)c["team"], (int?)c["number"]);
        }

        /// <summary>A referee's call in words for its bubble (kam, 2026-11-16: "do not abbreviate referee
        /// commands in the cloud text").</summary>
        public static string CallText(string call, string team, int? number)
        {
            string s = call switch
            {
                "kick_off" => "Kick-off", "kick_in" => "Kick-in", "corner_kick" => "Corner kick", "goal_clearance" => "Goal clearance",
                "free_kick" => "Free kick", "direct_free_kick" => "Direct free kick", "penalty_kick" => "Penalty kick",
                "second_penalty_kick" => "Second penalty kick", "drop_ball" => "Dropped ball", "goal" => "Goal",
                "half_time" => "Half-time", "period_end" => "End of the period", "time_up" => "Full time", "timeout" => "Timeout",
                "video_support" => "Video Support", "vs_goal" => "Video Support: goal", "vs_no_goal" => "Video Support: no goal",
                "vs_stands" => "Video Support: the decision stands", "foul" => "Foul", "yellow_card" => "Yellow card",
                "red_card" => "Red card", "play_on" => "Play on",
                _ => (call ?? "").Replace('_', ' '),
            };
            if (team != null) s += " " + team;
            if (number != null) s += " #" + number;
            return s;
        }

        /// <summary>The goal end (+1 east) and side (+1 north) the ball hit in the last second, else null.</summary>
        public (int, int)? FrameHit()
        {
            var h = View("frame_hit") as JObject;
            if (h == null) return null;
            long at = (long?)h["at_ms"] ?? long.MinValue / 2;
            if (SimTimeMs - at >= 1000) return null;
            return ((int?)h["x"] ?? 1, (int?)h["y"] ?? 1);
        }

        /// <summary>
        /// The part of the World a pitch view shows (meters): 4 m beyond each goal line, and from just
        /// above the top row of boards to just below the coach areas, the same margin at both (kam,
        /// 2026-11-16).
        /// </summary>
        public (float left, float top, float right, float bottom) Frame()
        {
            const float margin = 0.6f;
            float hl = Length / 2, hw = Width / 2, top = hw + 1, bottom = -hw - 1;
            foreach (var b in Ads?["boards"] as JArray ?? new JArray())
            {
                float y = (float?)b["t"]?[1] ?? 0, h = (float?)b["h"] ?? 0.8f;
                top = Mathf.Max(top, y + h / 2); bottom = Mathf.Min(bottom, y - h / 2);
            }
            foreach (var a in FieldState["technical_areas"] as JArray ?? new JArray())
                if (a["coach_area"]?["y"] is JArray ys && ys.Count == 2)
                    bottom = Mathf.Min(bottom, Mathf.Min((float)ys[0], (float)ys[1]));
            return (-hl - 4, top + margin, hl + 4, bottom - margin);
        }

        /// <summary>In a Video Support review: the scene's retrieval in percent, else null.</summary>
        public int? VideoSupportPct() =>
            PlayMode == "video_support" ? Mathf.Clamp((int?)Rules["video_support"]?["loaded_pct"] ?? 0, 0, 100) : (int?)null;

        /// <summary>
        /// Each side's goals for the score bar (kam, 2026-11-16: "who scored at what time in minutes"):
        /// the scorer's number and the minute, an own goal marked.
        /// </summary>
        public string GoalLines(string side)
        {
            var parts = new List<string>();
            foreach (var g in View("goals") as JArray ?? new JArray())
                if ((string)g["team"] == side)
                    parts.Add(((int?)g["number"] is int n ? $"#{n} " : "") + ((bool?)g["own_goal"] == true ? "(OG) " : "") + $"{(int?)g["minute"] ?? 0}'");
            return string.Join("  ", parts);
        }

        /// <summary>The match clock as a football clock: the period and mm:ss.</summary>
        public string MatchClock()
        {
            long ms = ClockMs;
            // (the period the engine's record, ADR-0050: missed here on 2026-11-27, found by the moved
            // tests in v6 Phase 2; kam, 2026-12-08: "Fix it (Recommended)")
            return $"{PeriodName(Period)}  {ms / 60000:00}:{ms / 1000 % 60:00}";
        }

        /// <summary>A side's Video Support challenges left: this period's, within the match's most (kam, 2026-11-16).</summary>
        public int ChallengesLeft(string side)
        {
            var vs = Rules["video_support"];
            int left = (int?)vs?["left"]?[side] ?? 1, used = (int?)vs?["used"]?[side] ?? 0, most = (int?)vs?["max"] ?? 3;
            return Mathf.Max(0, Mathf.Min(left, most - used));
        }

        /// <summary>The coaches whose timeout request waits for the referee.</summary>
        public HashSet<string> PendingCoaches()
        {
            var set = new HashSet<string>();
            if (Rules["timeout_requests"] is JObject q)
                foreach (var p in q.Properties())
                    if (p.Value is JObject o && (string)o["coach"] is string c) set.Add(c);
            return set;
        }

        /// <summary>The result line once the match is over, else null.</summary>
        public string Result()
        {
            if (Doc["score"] is JObject s && s.Count > 0 || PlayMode == "time_up")
                return $"Full time {Score("A")} – {Score("B")}";
            return null;
        }

        /// <summary>The referee's match report as it settled the match (kam, 2026-11-23, BB200: "Referee
        /// reports"), one line per late interval, "nothing noted" for an empty one; null before it
        /// settled, or for a World recorded before.</summary>
        public List<string> RefereeReport()
        {
            if (!(Doc["stats"]?["report"] is JObject rep)) return null;
            var lines = new List<string>();
            if (rep["items"] is JArray items)
                foreach (var e in items)
                {
                    if (!(e is JObject o) || (string)o["what"] != "interval_exceeded") continue;
                    long ms = (long?)o["late_ms"] ?? 0;
                    long s = (ms + 500) / 1000;
                    string late = s >= 60 ? $"{s / 60} min {s % 60} s" : $"{s} s";
                    lines.Add($"period {(long?)o["period"] ?? 0} started {late} late");
                }
            if (lines.Count == 0) lines.Add("nothing noted");
            return lines;
        }

        public static string Readable(string call)
        {
            if (string.IsNullOrEmpty(call)) return call;
            return char.ToUpperInvariant(call[0]) + call.Substring(1).Replace('_', ' ');
        }
    }
}
