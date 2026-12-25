using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Vexus.Viewer.World
{
    /// <summary>The words the screen shows of what it plays (v6 Phase 3).</summary>
    public static class ViewerLabels
    {
        /// <summary>A stamina bar's colour (kam, 2026-12-09: "with similar colors rangin from green
        /// to red, very similar to PES or FIFA"): green fresh, yellow half spent, red spent.</summary>
        public static (float r, float g, float b) StaminaColour(float stamina)
        {
            float s = Math.Max(0f, Math.Min(1f, stamina));
            return s >= .5f ? ((1f - s) * 2f * .95f, .82f, .18f) : (.95f, s * 2f * .82f, .18f);
        }
        /// <summary>A clip's mark (UP26, kam, 2026-12-08: "Marked as a clip"; 2026-12-09: "We have
        /// a "| LIVE" on the top right, use "o REC" or "o CLIP" for the clips"): `● CLIP` and its
        /// source, in the place a match of this platform shows `LIVE`.</summary>
        public static string Clip(string source) =>
            string.IsNullOrWhiteSpace(source) ? "● CLIP" : $"● CLIP  ·  {source.Trim()}";

        /// <summary>The state tag beside the score: `LIVE` for a match of this platform as it is
        /// played, `● REPLAY` for one that has ended, replayed (kam, 2026-12-09: "if not, and
        /// replaying a mir, it should be "o REPLAY""); a scenario's own words; else a clip,
        /// marked, and what it waits on or whether it is paused.</summary>
        public static string State(bool live, bool liveRequested, bool paused, string scenario,
            bool scenarioDone, string clipSource, bool replay = false)
        {
            if (live) return replay ? (paused ? "● REPLAY  ·  PAUSED" : "● REPLAY") : "LIVE";
            if (scenario != null) return scenarioDone ? "SCENARIO COMPLETE" : "SCENARIO";
            string clip = Clip(clipSource);
            if (liveRequested) return clip + "  ·  WAITING FOR THE MATCH";
            return paused ? clip + "  ·  PAUSED" : clip;
        }

        /// <summary>A player's side and number drawn beside it in a drill (kam, 2026-12-12: "show
        /// the A7 or B3 next to the player in both views, in drill mode only"): `A7`, as the 2D
        /// view's `playerLabel`; empty when its side is not known (an official, a coach).</summary>
        public static string PlayerLabel(string side, int number) =>
            string.IsNullOrEmpty(side) ? "" : side + number;

        /// <summary>What stands over a player's head (kam, 2026-12-17: "the settings tab is both applied to
        /// 2d and 3d"): its side and number when numbers are shown, its name when names are shown, both as
        /// "A7 Harris"; empty when neither.</summary>
        public static string OverHead(string label, string name, bool numbers, bool names)
        {
            string number = numbers ? label ?? "" : "";
            string named = names ? name ?? "" : "";
            return number.Length > 0 && named.Length > 0 ? number + " " + named : number + named;
        }

        /// <summary>P11's markers on the label over a Player (ADR-0285, as the web viewer's): a Bot's in pink (kam:
        /// "do not use black font for bots, use pink instead"), the captain's (C), a caution's yellow card; rich text.</summary>
        public static string Marked(string over, bool captain, bool cautioned, bool bot)
        {
            string text = bot && over.Length > 0 ? $"<color=#FF8FC8>{over}</color>" : over;
            if (captain) text = text.Length > 0 ? text + " (C)" : "(C)";
            if (cautioned) text += (text.Length > 0 ? " " : "") + "<color=#FFD21F>▮</color>";
            return text;
        }

        /// <summary>What the pointer on a player shows (kam, 2026-12-12: "when hover over the playr
        /// in the pitch in both 2d and 3d viewer, must show the name, the side (A/B) and the number
        /// of the player like a tooltip"), as the 2D view's `hoverText`: its name (the World's
        /// `metadata.display_name`) over `side A · number 7`; an official's or a coach's name over
        /// its kind; the second line alone when it has no name.</summary>
        public static string HoverText(string name, string label, string kind)
        {
            string who = string.IsNullOrEmpty(label)
                ? kind ?? ""
                : $"side {label.Substring(0, 1)} · number {label.Substring(1)}";
            return string.IsNullOrEmpty(name) ? who : $"{name}\n{who}";
        }
    }

    /// <summary>Which body the pointer is on (kam, 2026-12-12: "when hover over the playr in the
    /// pitch ... like a tooltip"): each body a line on the screen from its feet to its head, the
    /// nearest such line to the pointer within `radius` pixels.</summary>
    public static class PointerPick
    {
        /// <summary>The index of the body nearest the point (`x`, `y`) within `radius`, or -1:
        /// none that close. Screen pixels, any one origin for all.</summary>
        public static int Nearest(IReadOnlyList<(float footX, float footY, float headX, float headY)> bodies,
            float x, float y, float radius)
        {
            int best = -1;
            float bestDistance = radius * radius;
            for (int i = 0; bodies != null && i < bodies.Count; i++)
            {
                float distance = SquaredDistanceToSegment(bodies[i], x, y);
                if (distance <= bestDistance) { bestDistance = distance; best = i; }
            }
            return best;
        }

        static float SquaredDistanceToSegment((float footX, float footY, float headX, float headY) body, float x, float y)
        {
            float dx = body.headX - body.footX, dy = body.headY - body.footY;
            float length = dx * dx + dy * dy;
            float t = length <= 1e-6f ? 0f : ((x - body.footX) * dx + (y - body.footY) * dy) / length;
            t = Math.Max(0f, Math.Min(1f, t));
            float px = body.footX + t * dx - x, py = body.footY + t * dy - y;
            return px * px + py * py;
        }
    }

    /// <summary>One Instance the watcher may open from the list a clip ends on.</summary>
    public sealed class MatchRow
    {
        public string InstanceId, MatchId, Home, Away, Status;
        /// <summary>An ended Instance plays through the replay call; one under way, live.</summary>
        public bool Replay => Status == "finished";
        public string Caption => $"{Home}  –  {Away}  ·  {(Replay ? "replay" : Status)}";
    }

    /// <summary>The list a clip ends on (kam, 2026-12-08: "Stop, then the list"; 2026-12-09:
    /// "In-app list, as the Match Viewer (Recommended)"): the Matches the watcher may see, as the
    /// Match Viewer reads them (`GET /matches`, each one's `GET /matches/{id}/instances`), each
    /// Instance that has begun, the newest Match first and its newest Instance first.</summary>
    public static class MatchList
    {
        static readonly HashSet<string> Watchable = new HashSet<string> { "running", "paused", "finished" };

        public static List<MatchRow> Rows(JArray matches, IDictionary<string, JArray> instances,
            IDictionary<string, string> teamNames)
        {
            var rows = new List<MatchRow>();
            if (matches == null) return rows;
            foreach (var m in matches.OfType<JObject>())
            {
                string matchId = (string)m["id"];
                if (matchId == null || !instances.TryGetValue(matchId, out var list) || list == null) continue;
                var entrants = m["entrants"] as JArray;
                string Team(int i)
                {
                    string id = entrants != null && entrants.Count > i ? (string)entrants[i]?["team_id"] : null;
                    return id != null && teamNames.TryGetValue(id, out var name) ? name : (i == 0 ? "Home" : "Away");
                }
                foreach (var i in list.OfType<JObject>().Reverse())
                {
                    string status = (string)i["status"];
                    if (status == null || !Watchable.Contains(status)) continue;
                    rows.Add(new MatchRow
                    {
                        InstanceId = (string)i["id"], MatchId = matchId, Status = status,
                        Home = Team(0), Away = Team(1),
                    });
                }
            }
            return rows;
        }
    }

    /// <summary>The credential the web build's page hands it (UP23, kam, 2026-12-08: "Whoever may
    /// watch 2D"; 2026-12-09: "postMessage"): the page posts `{type: "vexus-credential", token,
    /// instance, replay}` from the build's own origin; the build reads nothing from its address.</summary>
    public sealed class PageCredential
    {
        public const string Type = "vexus-credential";
        /// <summary>The page's options for the build it hosts, at any time (kam, 2026-12-09: "the
        /// scorboard shown in the stadium viewer can be shown or hidden so it doesnt conflict with
        /// the one already in the page"): `{type: "vexus-stadium-options", hud}`.</summary>
        public const string OptionsType = "vexus-stadium-options";
        public string Token, Instance;
        public bool Replay;
        /// <summary>Whether the viewer draws its own score strip and captions over the match; null
        /// when the page says nothing of it.</summary>
        public bool? Hud;

        /// <summary>The page's options message, or null: another type or none named.</summary>
        public static bool? HudOf(string json) => Option(json, "hud");

        /// <summary>One of the page's switches (kam, 2026-12-09: the scoreboard, "also for the
        /// referee decision, and mini pitch"): `hud` (all three), `scoreboard`, `decisions`,
        /// `radar`; null when the message names none or is another's.</summary>
        public static bool? Option(string json, string name)
        {
            JObject o;
            try { o = JObject.Parse(json ?? ""); }
            catch (Exception) { return null; }
            if ((string)o["type"] != OptionsType && (string)o["type"] != Type) return null;
            return o[name]?.Type == JTokenType.Boolean ? (bool)o[name] : (bool?)null;
        }

        /// <summary>Whether each player's side and number is drawn beside it (kam, 2026-12-12:
        /// "show the A7 or B3 next to the player in both views, in drill mode only"): the page's
        /// options message's `labels`, true for a drill; an options message without it says
        /// false; any other message leaves `now` as it is.</summary>
        public static bool LabelsOf(string json, bool now)
        {
            JObject o;
            try { o = JObject.Parse(json ?? ""); }
            catch (Exception) { return now; }
            if ((string)o["type"] != OptionsType) return now;
            return o["labels"]?.Type == JTokenType.Boolean && (bool)o["labels"];
        }

        /// <summary>The Actor ringed at its feet on the pitch (kam, 2026-12-12: "i didnt mean to
        /// draw a circle on hte mini pitch aroudn the selected player. i meant on the pitch
        /// itself"): the page's options message's `ringed`, the held drill's inspected Actor; an
        /// options message without it says none; any other message leaves `now` as it is.</summary>
        public static string RingedOf(string json, string now)
        {
            JObject o;
            try { o = JObject.Parse(json ?? ""); }
            catch (Exception) { return now; }
            if ((string)o["type"] != OptionsType) return now;
            return o["ringed"]?.Type == JTokenType.String ? (string)o["ringed"] : null;
        }

        /// <summary>The World's version the page shows while its drill is held (kam, 2026-12-12: "i
        /// see on the mini-ptch tht the ball is out o the goal area when rewinding back, but the 3d
        /// viewer doest show it"): the page's options message's `shown`, a tick stepped back to; an
        /// options message without it says the live World; any other message leaves `now`.</summary>
        public static long? ShownOf(string json, long? now)
        {
            JObject o;
            try { o = JObject.Parse(json ?? ""); }
            catch (Exception) { return now; }
            if ((string)o["type"] != OptionsType) return now;
            var v = o["shown"];
            return v != null && v.Type == JTokenType.Integer ? (long?)(long)v : null;
        }

        /// <summary>The message as the build's bridge receives it, or null: another type, no token,
        /// or not an object.</summary>
        public static PageCredential Parse(string json)
        {
            JObject o;
            try { o = JObject.Parse(json ?? ""); }
            catch (Exception) { return null; }
            if ((string)o["type"] != Type) return null;
            string token = (string)o["token"];
            if (string.IsNullOrWhiteSpace(token)) return null;
            string instance = (string)o["instance"];
            return new PageCredential
            {
                Token = token,
                Instance = string.IsNullOrWhiteSpace(instance) ? null : instance,
                Replay = o["replay"]?.Type == JTokenType.Boolean && (bool)o["replay"],
                Hud = o["hud"]?.Type == JTokenType.Boolean ? (bool)o["hud"] : (bool?)null,
            };
        }
    }
}
