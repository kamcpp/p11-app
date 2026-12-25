// The Stadium Viewer's reading of a 2D football World of this engine (v6 Phase 3): what it draws
// comes from the World only (UP10), and motion between two versions is interpolated (UP9).
using System.Collections.Generic;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using Vexus.Viewer.World;

namespace Vexus.Viewer.Tests
{
    public class StadiumWorldTests
    {
        // kam, 2026-12-12: "i didnt hear any whitles" ("Every referee whistle (Recommended)"): the
        // referee's last call read from the stats document's viewers' layer, every call whistled
        // but a card
        [Test]
        public void the_referees_last_call_is_read_and_every_call_but_a_card_is_whistled()
        {
            var world = JObject.Parse(@"{""version"": 7, ""clock"": {""sim_time_ms"": 400}, ""records"": {}}");
            var stats = JObject.Parse(@"{""view"": {""last_call"": {""call"": ""drill_start"", ""at_ms"": 400}}}");
            var s = StadiumWorld.Read(world, stats);
            Assert.AreEqual("drill_start", s.LastCall);
            Assert.AreEqual(400L, s.LastCallAtMs);
            Assert.IsNull(StadiumWorld.Read(world).LastCall);
            Assert.IsTrue(StadiumWorld.WhistledCall("drill_start"));
            Assert.IsTrue(StadiumWorld.WhistledCall("play"));
            Assert.IsTrue(StadiumWorld.WhistledCall("goal"));
            Assert.IsFalse(StadiumWorld.WhistledCall("yellow_card"));
            Assert.IsFalse(StadiumWorld.WhistledCall(null));
        }

        // a 2D football World in the shape the engine writes (its records, its watch Object, each
        // player's shirt in its state; a coach and a referee besides)
        static JObject World(long version, long simMs, float ballX, float keeperX, float keeperFacing, long watchMs = 60000) =>
            JObject.Parse(@"{
              ""version"": " + version + @", ""clock"": {""sim_time_ms"": " + simMs + @"},
              ""field"": {""state"": {""length"": 105, ""width"": 68}},
              ""records"": {""score"": {""A"": 1, ""B"": 0}, ""period"": 2, ""play_mode"": ""play_on"",
                            ""restart"": {""mode"": ""corner_kick"", ""team"": ""B""}},
              ""groups"": [
                {""group_id"": ""ga"", ""state"": {""side"": ""A""}, ""metadata"": {""display_name"": ""AFC Ajax"", ""short_name"": ""Ajax""}},
                {""group_id"": ""gb"", ""state"": {""side"": ""B""}, ""metadata"": {""display_name"": ""SK Rapid Wien""}},
                {""group_id"": ""go"", ""state"": {}}],
              ""objects"": [
                {""object_template"": ""ball"", ""state"": {""kind"": ""ball""}, ""body"": {""t"": [" + ballX + @", 6.0], ""v"": [2.0, 0.0]}},
                {""object_template"": ""watch"", ""state"": {""clock_ms"": " + watchMs + @", ""running"": true}}],
              ""actors"": [
                {""actor_id"": ""k"", ""group_id"": ""ga"", ""kinds"": [""player""], ""metadata"": {""last_name"": ""Keeper""},
                 ""state"": {""shirt"": {""side"": ""A"", ""number"": 16, ""goalkeeper"": true}},
                 ""body"": {""t"": [" + keeperX + @", 0.0], ""r"": " + keeperFacing + @", ""v"": [1.0, 0.0]}},
                {""actor_id"": ""s"", ""group_id"": ""gb"", ""kinds"": [""player""],
                 ""state"": {""shirt"": {""side"": ""B"", ""number"": 9, ""goalkeeper"": false}},
                 ""body"": {""t"": [10.0, -3.0], ""r"": 3.0, ""v"": [0.0, 0.0]}},
                {""actor_id"": ""c"", ""group_id"": ""ga"", ""kinds"": [""coach""], ""state"": {}, ""body"": {""t"": [11.0, 36.0], ""r"": 0}},
                {""actor_id"": ""r"", ""group_id"": ""go"", ""kinds"": [""referee""], ""state"": {}, ""body"": {""t"": [0.0, 0.0], ""r"": 0}}]
            }");

        /// <summary>kam, 2026-12-17: "show what they say as clouds in the 3d view": what each Actor says
        /// now, from the viewers' layer's sayings; shown for its hold, the later of two, no third leg.</summary>
        [Test]
        public void what_each_actor_says_now_is_read_for_its_cloud()
        {
            var said = JArray.Parse(@"[
                {""actor"": ""ref"", ""command"": ""ENDS"", ""args"": ""B,B"", ""to"": ""ALL"", ""at_ms"": 1000, ""hold_ms"": 3000, ""leg"": 1},
                {""actor"": ""b22"", ""command"": ""CHOOSE"", ""args"": ""KICK_OFF"", ""to"": ""REF"", ""at_ms"": 1000, ""hold_ms"": 3000, ""leg"": 1},
                {""actor"": ""b22"", ""command"": ""COME_OFF"", ""args"": """", ""to"": ""ALL"", ""at_ms"": 2000, ""hold_ms"": 3000, ""leg"": 1},
                {""actor"": ""a3"", ""command"": ""COPY"", ""args"": ""4"", ""to"": ""REF"", ""at_ms"": 2000, ""hold_ms"": 3000, ""leg"": 3},
                {""actor"": ""a9"", ""command"": ""TAKE"", ""to"": ""A7"", ""at_ms"": 9000}]");
            var at = StadiumWorld.SayingsAt(said, 2500);
            Assert.AreEqual("ENDS B, B", at["ref"]);
            Assert.AreEqual("COME OFF", at["b22"]);
            Assert.IsFalse(at.ContainsKey("a3"));
            Assert.IsFalse(at.ContainsKey("a9"));
            // (before it is said and after its hold: nothing; one that names no hold is shown 3 s)
            Assert.AreEqual(0, StadiumWorld.SayingsAt(said, 500).Count);
            Assert.AreEqual("CHOOSE KICK_OFF → REF".Replace("KICK_OFF", "KICK_OFF"), StadiumWorld.SayingsAt(said, 1500)["b22"]);
            Assert.AreEqual("TAKE → A7", StadiumWorld.SayingsAt(said, 11000)["a9"]);
            Assert.AreEqual(0, StadiumWorld.SayingsAt(said, 13000).Count);
            Assert.AreEqual(0, StadiumWorld.SayingsAt(null, 0).Count);
            // (and a snapshot read with its stats document carries them)
            var world = JObject.Parse(@"{""version"": 7, ""clock"": {""sim_time_ms"": 2500}, ""records"": {}}");
            var stats = new JObject { ["view"] = new JObject { ["said"] = said } };
            Assert.AreEqual("COME OFF", StadiumWorld.Read(world, stats).Sayings["b22"]);
        }

        [Test]
        public void TheBallThePlayersAndTheMatchStateComeFromTheWorld()
        {
            var s = StadiumWorld.Read(World(40, 8000, 23.5f, -46.3f, 0.1f));
            Assert.AreEqual(40, s.Version);
            Assert.AreEqual(8000, s.SimMs);
            Assert.IsTrue(s.HasBall);
            Assert.AreEqual(23.5f, s.BallX, 1e-4f);
            Assert.AreEqual(6.0f, s.BallY, 1e-4f);
            Assert.AreEqual((1, 0), (s.ScoreA, s.ScoreB));
            Assert.AreEqual(2, s.Period);
            Assert.AreEqual(60000, s.PlayingMs, "the playing time is 2D football's watch Object's");
            Assert.AreEqual("play_on", s.PlayMode);
            Assert.AreEqual(("corner_kick", "B"), (s.RestartMode, s.RestartTeam));
            Assert.AreEqual((105f, 68f), (s.Length, s.Width));
        }

        [Test]
        public void OnlyThePlayersAreDrawnAsPlayersWithTheirShirts()
        {
            var s = StadiumWorld.Read(World(40, 8000, 0f, -46.3f, 0.1f));
            Assert.AreEqual(2, s.Players.Count, "the coach and the referee are not players");
            var keeper = s.Players.Find(p => p.Id == "k");
            Assert.AreEqual(("A", 16, true, "Keeper"), (keeper.Side, keeper.Number, keeper.Keeper, keeper.Name));
            Assert.AreEqual((-46.3f, 0.1f), (keeper.X, keeper.Facing));
            var striker = s.Players.Find(p => p.Id == "s");
            Assert.AreEqual(("B", 9, false), (striker.Side, striker.Number, striker.Keeper));
        }

        // kam, 2026-12-12: "must show the name, the side (A/B) and the number of the player like a
        // tooltip": the name the pointer shows is the Actor's metadata.display_name, the 2D view's
        [Test]
        public void the_name_the_pointer_shows_is_the_actors_display_name()
        {
            var world = World(40, 8000, 0f, -46.3f, 0.1f);
            world["actors"][0]["metadata"]["display_name"] = "Kees Keeper";
            world["actors"][3]["metadata"] = JObject.Parse(@"{""display_name"": ""Rita Referee"", ""last_name"": ""Referee""}");
            var s = StadiumWorld.Read(world);
            Assert.AreEqual(("Kees Keeper", "Keeper"), (s.Players.Find(p => p.Id == "k").DisplayName, s.Players.Find(p => p.Id == "k").Name));
            Assert.IsNull(s.Players.Find(p => p.Id == "s").DisplayName, "none carried");
            Assert.AreEqual("Rita Referee", s.Figures.Find(f => f.Id == "r").DisplayName);
        }

        // the World of a finished match on the plane (2026-12-08): its restart, a Group's metadata, an
        // Actor's metadata and a player's shirt may be JSON nulls; the first replay of a real match
        // stopped on one
        // v6 Phase 4 (UP11, kam: "Every Actor, from the start (Recommended)"): every Actor of the
        // World is drawn, a player as a player and an official or a coach as a figure at its
        // place, its kind and its side kept; an Actor of no kind the viewer draws is left out
        [Test]
        public void EveryActorOfTheWorldIsDrawnTheOfficialsAndCoachesAsFigures()
        {
            var w = World(40, 8000, 23.5f, -46.3f, 0.1f);
            var actors = (JArray)w["actors"];
            actors.Add(JObject.Parse(@"{""actor_id"": ""a1"", ""group_id"": ""go"", ""kinds"": [""assistant_referee""], ""state"": {}, ""body"": {""t"": [5.0, -34.5], ""r"": 1.57}, ""fatigue"": {""stamina"": 12000, ""stamina_max"": 24000}}"));
            actors.Add(JObject.Parse(@"{""actor_id"": ""f4"", ""group_id"": ""go"", ""kinds"": [""fourth_official""], ""state"": {}, ""body"": {""t"": [0.0, 36.0], ""r"": -1.57}}"));
            actors.Add(JObject.Parse(@"{""actor_id"": ""x"", ""group_id"": ""go"", ""kinds"": [""ball_boy""], ""state"": {}, ""body"": {""t"": [0.0, 40.0], ""r"": 0}}"));
            var s = StadiumWorld.Read(w);
            Assert.AreEqual(2, s.Players.Count, "the players");
            Assert.AreEqual(4, s.Figures.Count, "the coach, the referee, the assistant, the fourth official");
            var coach = s.Figures.Find(f => f.Id == "c");
            Assert.AreEqual("coach", coach.Kind);
            Assert.AreEqual("A", coach.Side);
            Assert.AreEqual(36f, coach.Y, 1e-4f);
            Assert.IsNull(s.Figures.Find(f => f.Id == "f4").Side, "an official's is no side");
            Assert.IsFalse(s.Figures.Exists(f => f.Id == "x"));
            // (kam: "also show stamina for referee and others")
            Assert.AreEqual(.5f, s.Figures.Find(f => f.Id == "a1").Stamina, 1e-4f);
            // between two versions a figure moves too
            var later = World(41, 8200, 23.5f, -46.3f, 0.1f);
            ((JArray)later["actors"]).Add(JObject.Parse(@"{""actor_id"": ""a1"", ""group_id"": ""go"", ""kinds"": [""assistant_referee""], ""state"": {}, ""body"": {""t"": [7.0, -34.5], ""r"": 1.57}}"));
            var mid = StadiumWorld.Between(s, StadiumWorld.Read(later), 8100);
            Assert.AreEqual(6f, mid.Figures.Find(f => f.Id == "a1").X, 1e-4f);
        }

        // v6 Phase 4 (UP12, kam: "Team's colours, stand-in faces (Recommended)"): each side's Team
        // and its colours as the World's group carries them, kept between versions; a group with
        // none leaves them unset
        [Test]
        public void EachSidesTeamAndColoursComeFromTheWorldsGroups()
        {
            var w = World(40, 8000, 23.5f, -46.3f, 0.1f);
            var ga = (JObject)((JArray)w["groups"])[0];
            ga["metadata"]["id"] = "team-a";
            ga["metadata"]["colors"] = JObject.Parse(@"{""primary"": ""#2F9BD8"", ""secondary"": ""#0B2D6B""}");
            var s = StadiumWorld.Read(w);
            Assert.AreEqual("team-a", s.TeamIdA);
            Assert.AreEqual("#2F9BD8", s.PrimaryA);
            Assert.AreEqual("#0B2D6B", s.SecondaryA);
            Assert.IsNull(s.PrimaryB, "side B's group carries no colours");
            var mid = StadiumWorld.Between(s, StadiumWorld.Read(w), 8000);
            Assert.AreEqual("#2F9BD8", mid.PrimaryA);
        }

        // kam, 2026-12-09: "show the stamina bar on top of their head with similar colors rangin
        // from green to red, very similar to PES or FIFA": a player's stamina from its World's
        // fatigue, green fresh, yellow half spent, red spent; none when the World carries none
        [Test]
        public void APlayersStaminaComesFromItsFatigueGreenFreshToRedSpent()
        {
            var w = World(40, 8000, 23.5f, -46.3f, 0.1f);
            ((JObject)((JArray)w["actors"])[0])["fatigue"] = JObject.Parse(@"{""stamina"": 6000, ""stamina_max"": 24000}");
            var s = StadiumWorld.Read(w);
            Assert.AreEqual(.25f, s.Players.Find(p => p.Id == "k").Stamina, 1e-4f);
            Assert.AreEqual(-1f, s.Players.Find(p => p.Id == "s").Stamina, "no fatigue carried");
            var (r, g, _) = ViewerLabels.StaminaColour(1f);
            Assert.IsTrue(g > .7f && r < .1f, "fresh is green");
            (r, g, _) = ViewerLabels.StaminaColour(.5f);
            Assert.IsTrue(r > .8f && g > .7f, "half spent is yellow");
            (r, g, _) = ViewerLabels.StaminaColour(0f);
            Assert.IsTrue(r > .8f && g < .1f, "spent is red");
        }

        // v6 Phase 4 ("with their hand signs and flags as the World carries them"): an official's
        // sign, a call or an assistant's flag, read from its hands while the World holds it, none
        // after its time
        [Test]
        public void AnOfficialsHandSignIsReadWhileTheWorldHoldsIt()
        {
            var w = World(40, 8000, 23.5f, -46.3f, 0.1f);
            var referee = (JObject)((JArray)w["actors"])[3];
            referee["wearables"] = JArray.Parse(@"[{""kind"": ""sensor"", ""state"": null}, {""kind"": ""actuator"", ""state"": {""hand_sign"": {""word"": ""COME"", ""until_ms"": 9000}}}]");
            Assert.AreEqual("COME", StadiumWorld.Read(w).Figures.Find(f => f.Id == "r").Sign);
            Assert.IsNull(StadiumWorld.Read(World(41, 9500, 23.5f, -46.3f, 0.1f)).Figures.Find(f => f.Id == "r").Sign);
            Assert.IsNull(StadiumWorld.SignOf(referee, 9000), "its time is over");
        }

        // UP13 ("Its own score strip, radar, half-time and full-time panels fed from the World and
        // the stats document"): each side's counts read from the stats document, kept between
        // versions; none without one
        [Test]
        public void EachSidesCountsComeFromTheStatsDocument()
        {
            var stats = JObject.Parse(@"{""A"": {""possession_ticks"": 336, ""shot"": 2, ""shot_on_target"": 1, ""pass"": 12}, ""B"": {""corner_kick"": 3}}");
            var s = StadiumWorld.Read(World(40, 8000, 23.5f, -46.3f, 0.1f), stats);
            Assert.AreEqual(336, s.StatsA["possession_ticks"]);
            Assert.AreEqual(2, s.StatsA["shot"]);
            Assert.AreEqual(3, s.StatsB["corner_kick"]);
            Assert.IsFalse(s.StatsB.ContainsKey("shot"), "a count not yet begun");
            var mid = StadiumWorld.Between(s, StadiumWorld.Read(World(41, 8200, 23.5f, -46.3f, 0.1f), stats), 8100);
            Assert.AreEqual(12, mid.StatsA["pass"]);
            Assert.AreEqual(0, StadiumWorld.Read(World(40, 8000, 23.5f, -46.3f, 0.1f)).StatsA.Count);
        }

        // v6 Phase 4 ("A substitution: the one going off and the one coming on drawn as the World
        // moves them"; "a substitution changes who is on the pitch"): a substitute on its bench is
        // drawn there; after the substitution the World has it on the pitch and the one replaced
        // off it, and the viewer draws each where the World puts it
        [Test]
        public void ASubstitutionChangesWhoIsOnThePitch()
        {
            var before = World(40, 8000, 23.5f, -46.3f, 0.1f);
            ((JArray)before["actors"]).Add(JObject.Parse(@"{""actor_id"": ""sub"", ""group_id"": ""ga"", ""kinds"": [""player""], ""state"": {""shirt"": {""side"": ""A"", ""number"": 19}, ""bench"": true}, ""body"": {""t"": [5.5, 39.5], ""r"": 0}}"));
            var after = World(41, 8200, 23.5f, -46.3f, 0.1f);
            var keeper = (JObject)((JArray)after["actors"])[0];
            keeper["body"]["t"] = new JArray(4.0, 36.5);
            ((JArray)after["actors"]).Add(JObject.Parse(@"{""actor_id"": ""sub"", ""group_id"": ""ga"", ""kinds"": [""player""], ""state"": {""shirt"": {""side"": ""A"", ""number"": 19}, ""bench"": false}, ""body"": {""t"": [-40.0, 0.0], ""r"": 0}}"));
            bool OnPitch(StadiumSnapshot s, string id) { var p = s.Players.Find(x => x.Id == id); return System.Math.Abs(p.X) <= 52.5f && System.Math.Abs(p.Y) <= 34f; }
            var a = StadiumWorld.Read(before);
            var b = StadiumWorld.Read(after);
            Assert.IsFalse(OnPitch(a, "sub"), "on its bench before");
            Assert.IsTrue(OnPitch(a, "k"));
            Assert.IsTrue(OnPitch(b, "sub"), "on the pitch after");
            Assert.IsFalse(OnPitch(b, "k"), "the one replaced off it");
            Assert.AreEqual(a.Players.Count, b.Players.Count, "the same bodies, moved");
        }

        [Test]
        public void AWorldWithNullsWhereObjectsMayBeIsRead()
        {
            var w = JObject.Parse(@"{""version"": 9, ""clock"": {""sim_time_ms"": 614400},
              ""records"": {""restart"": null, ""score"": {""A"": 1, ""B"": 0}, ""period"": 2, ""play_mode"": ""time_up""},
              ""groups"": [{""group_id"": ""go"", ""state"": null, ""metadata"": null}],
              ""objects"": [{""object_template"": ""watch"", ""state"": {""clock_ms"": 180000, ""running"": false}}],
              ""actors"": [{""actor_id"": ""p"", ""kinds"": [""player""], ""metadata"": null,
                            ""state"": {""shirt"": null, ""number"": 7}, ""body"": {""t"": [1.0, 2.0], ""r"": 0.5}}]}");
            var s = StadiumWorld.Read(w);
            Assert.IsNull(s.RestartMode);
            Assert.AreEqual(("time_up", 180000L), (s.PlayMode, s.PlayingMs));
            Assert.AreEqual(1, s.Players.Count);
            Assert.AreEqual((7, (string)null), (s.Players[0].Number, s.Players[0].Name));
        }

        [Test]
        public void ASideIsNamedByItsTeamsShortNameElseItsDisplayName()
        {
            var s = StadiumWorld.Read(World(40, 8000, 0f, 0f, 0f));
            Assert.AreEqual(("Ajax", "SK Rapid Wien"), (s.NameA, s.NameB));
        }

        [Test]
        public void BetweenTwoVersionsPlacesAndTheBallAreInterpolated()
        {
            var a = StadiumWorld.Read(World(40, 8000, 20f, -46f, 0f, 60000));
            var b = StadiumWorld.Read(World(41, 8200, 22f, -45f, 0.4f, 60200));
            var m = StadiumWorld.Between(a, b, 8100);
            Assert.AreEqual(21f, m.BallX, 1e-4f);
            var keeper = m.Players.Find(p => p.Id == "k");
            Assert.AreEqual(-45.5f, keeper.X, 1e-4f);
            Assert.AreEqual(0.2f, keeper.Facing, 1e-4f);
            Assert.AreEqual(60100, m.PlayingMs);
            Assert.AreEqual(8100, m.SimMs);
        }

        [Test]
        public void AFacingTurnsTheShortWayAcrossTheHalfTurn()
        {
            var a = StadiumWorld.Read(World(40, 8000, 0f, 0f, 3.0f));
            var b = StadiumWorld.Read(World(41, 8200, 0f, 0f, -3.0f));
            var keeper = StadiumWorld.Between(a, b, 8100).Players.Find(p => p.Id == "k");
            Assert.AreEqual(System.Math.PI, System.Math.Abs(keeper.Facing), 1e-3, "through the half turn, not through nought");
        }

        [Test]
        public void ATimeOutsideTheTwoVersionsHoldsAtTheNearestOne()
        {
            var a = StadiumWorld.Read(World(40, 8000, 20f, 0f, 0f));
            var b = StadiumWorld.Read(World(41, 8200, 22f, 0f, 0f));
            Assert.AreEqual(20f, StadiumWorld.Between(a, b, 7000).BallX, 1e-4f);
            Assert.AreEqual(22f, StadiumWorld.Between(a, b, 9000).BallX, 1e-4f);
        }

        // UP8 (kam: "Trace first, no engine change"): a player's contacts are the stats document's
        // viewers' layer stamps, read against the time drawn
        static JObject Stats(string json) => JObject.Parse(@"{""view"": {""actors"": {""k"": " + json + "}}}");

        [Test]
        public void AKickIsDrawnForAMomentAfterItsTimeAndADribblesTapApart()
        {
            var s = StadiumWorld.Read(World(40, 8000, 0f, 0f, 0f), Stats(@"{""kicked_at_ms"": 7800, ""kick_power"": 0.6, ""kick_dir"": 1.5}"));
            var k = s.Players.Find(p => p.Id == "k");
            Assert.AreEqual(("kick", 0.2f, 1.5f), StadiumWorld.ContactOf(k, 8000));
            Assert.IsNull(StadiumWorld.ContactOf(k, 9000).kind, "a second on: over");
            Assert.IsNull(StadiumWorld.ContactOf(k, 7700).kind, "not before it");
            k.KickPower = 0.1f;
            Assert.AreEqual("tap", StadiumWorld.ContactOf(k, 8000).kind);
        }

        [Test]
        public void ATackleIsDrawnBeforeTheKickItCameWith()
        {
            var s = StadiumWorld.Read(World(40, 8000, 0f, 0f, 0f),
                Stats(@"{""kicked_at_ms"": 7900, ""kick_power"": 0.5, ""tackled_at_ms"": 7900, ""tackle_dir"": -1.0}"));
            var k = s.Players.Find(p => p.Id == "k");
            Assert.AreEqual(("tackle", -1.0f), (StadiumWorld.ContactOf(k, 8000).kind, StadiumWorld.ContactOf(k, 8000).dir));
        }

        [Test]
        public void AKickStillToComeIsKnownFromTheVersionsBufferedAhead()
        {
            var now = StadiumWorld.Read(World(40, 8000, 0f, 0f, 0f));
            var ahead = StadiumWorld.Read(World(44, 8800, 0f, 0f, 0f), Stats(@"{""kicked_at_ms"": 8600, ""kick_power"": 0.7, ""kick_dir"": 0.3}"));
            var k = StadiumWorld.WithKicksAhead(now, ahead).Players.Find(p => p.Id == "k");
            Assert.AreEqual(0.6f, StadiumWorld.KickIn(k, 8000), 1e-4f);
            Assert.AreEqual(0.3f, k.NextKickDir, 1e-4f);
            Assert.AreEqual(-1f, StadiumWorld.KickIn(k, 8600), "once its time is reached it is no longer to come");
            Assert.AreEqual(-1f, StadiumWorld.KickIn(StadiumWorld.WithKicksAhead(now, ahead).Players.Find(p => p.Id == "k"), 7000),
                "more than a second ahead: not yet");
        }

        // v6's stamps of the viewers' layer (UP27) and the World's own hands
        [Test]
        public void AShotADribbleAndAPassAreDrawnByTheKicksKind()
        {
            Assert.AreEqual("shot", StadiumWorld.KickKindOf("shot", 0.9f));
            Assert.AreEqual("tap", StadiumWorld.KickKindOf("dribble", 0.4f), "a dribble by its kind, whatever its pace");
            Assert.AreEqual("kick", StadiumWorld.KickKindOf("pass", 0.05f), "a soft pass is still a pass");
            Assert.AreEqual("tap", StadiumWorld.KickKindOf(null, 0.05f), "a World before v6: by its pace");
        }

        [Test]
        public void TheBallInTheHandsIsHeldAndAThrowInsSetUpWaits()
        {
            var w = World(40, 8000, 0f, 0f, 0f);
            ((JObject)((JArray)w["objects"])[0])["holder_actor_id"] = "k";
            var s = StadiumWorld.Read(w, Stats(@"{""throw_setup_at_ms"": 7000}"));
            var k = s.Players.Find(p => p.Id == "k");
            Assert.IsTrue(k.Holds);
            Assert.AreEqual(("throw_setup", 1f), (StadiumWorld.ContactOf(k, 8000).kind, StadiumWorld.ContactOf(k, 8000).age));
            var held = StadiumWorld.Read(w);
            Assert.AreEqual("hold", StadiumWorld.ContactOf(held.Players.Find(p => p.Id == "k"), 8000).kind);
        }

        [Test]
        public void ABallLetGoFromTheHandsIsAThrowInWhenOneWaited()
        {
            var w0 = World(40, 8000, 0f, 0f, 0f);
            ((JObject)((JArray)w0["objects"])[0])["holder_actor_id"] = "k";
            w0["records"]["play_mode"] = "throw_in";
            w0["records"]["restart"] = JObject.Parse(@"{""mode"": ""throw_in"", ""team"": ""A""}");
            var before = StadiumWorld.Read(w0);
            var after = StadiumWorld.Read(World(41, 8200, 0f, 0f, 0f));
            StadiumWorld.MarkReleases(before, after);
            var k = after.Players.Find(p => p.Id == "k");
            Assert.AreEqual(("throw_in", 0.1f), (StadiumWorld.ContactOf(k, 8300).kind, StadiumWorld.ContactOf(k, 8300).age));
            // a keeper's ball let go in play is a hand's release
            w0["records"]["play_mode"] = "play_on";
            var inPlay = StadiumWorld.Read(w0);
            var next = StadiumWorld.Read(World(41, 8200, 0f, 0f, 0f));
            StadiumWorld.MarkReleases(inPlay, next);
            Assert.AreEqual("hand_release", StadiumWorld.ContactOf(next.Players.Find(p => p.Id == "k"), 8300).kind);
        }

        [Test]
        public void ADeflectionAndTheBallLostToATackleAreDrawn()
        {
            var s = StadiumWorld.Read(World(40, 8000, 0f, 0f, 0f), Stats(@"{""deflected_at_ms"": 7900, ""lost_at_ms"": 7800}"));
            var k = s.Players.Find(p => p.Id == "k");
            Assert.AreEqual("deflection", StadiumWorld.ContactOf(k, 8000).kind);
            Assert.AreEqual(0.2f, StadiumWorld.LostAgo(k, 8000), 1e-4f);
            Assert.AreEqual(-1f, StadiumWorld.LostAgo(k, 9000), "over after its moment");
        }

        // the measurement (2026-12-08): the engine ran at 0.42 of real time; the viewer plays at the
        // match's own pace (kam: "Play at the match's own pace (Recommended)")
        [Test]
        public void TheMatchsOwnPaceIsItsTimeOverTheVersionsArrivals()
        {
            var slow = new List<(long, double)> { (8000, 10.0), (8200, 10.48), (8400, 10.96) };
            Assert.AreEqual(400.0 / 960.0, StadiumWorld.Pace(slow), 1e-6);
            Assert.AreEqual(1.0, StadiumWorld.Pace(new List<(long, double)> { (8000, 10.0) }), "one arrival: real time");
            Assert.AreEqual(.1, StadiumWorld.Pace(new List<(long, double)> { (8000, 10.0), (8001, 20.0) }), "held at a tenth");
            Assert.AreEqual(2.0, StadiumWorld.Pace(new List<(long, double)> { (8000, 10.0), (18000, 10.1) }), "held at twice");
        }
    }
}
