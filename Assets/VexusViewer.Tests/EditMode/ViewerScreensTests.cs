// The Stadium Viewer's screens around a match (v6 Phase 3): a clip marked as one, the list a clip
// ends on, the credential its web page hands it.
using System.Collections.Generic;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using Vexus.Viewer.World;

namespace Vexus.Viewer.Tests
{
    public class ViewerScreensTests
    {
        // UP26 (kam: "Marked as a clip"; "use "o REC" or "o CLIP" for the clips"): a clip shows
        // `● CLIP` and its source where a match of this platform shows `LIVE`
        [Test]
        public void a_clip_is_marked_as_a_clip_with_its_source_where_a_match_shows_live()
        {
            Assert.AreEqual("LIVE", ViewerLabels.State(true, true, false, null, false, "BaselineMatch"));
            // (kam: "if not, and replaying a mir, it should be "o REPLAY"")
            Assert.AreEqual("● REPLAY", ViewerLabels.State(true, true, false, null, false, "BaselineMatch", replay: true));
            Assert.AreEqual("● CLIP  ·  BaselineMatch", ViewerLabels.State(false, false, false, null, false, "BaselineMatch"));
            Assert.AreEqual("● CLIP", ViewerLabels.Clip(" "));
            StringAssert.StartsWith("● CLIP  ·  BaselineMatch  ·  WAITING", ViewerLabels.State(false, true, false, null, false, "BaselineMatch"));
            StringAssert.EndsWith("PAUSED", ViewerLabels.State(false, false, true, null, false, "BaselineMatch"));
            Assert.AreEqual("SCENARIO", ViewerLabels.State(false, false, false, "corner drill", false, "BaselineMatch"));
        }

        // kam: "Stop, then the list"; "In-app list, as the Match Viewer": the Instances that have
        // begun, the newest Match first and its newest Instance first, each named by its Teams; a
        // finished one opens as a replay
        [Test]
        public void the_list_a_clip_ends_on_holds_the_instances_that_have_begun_newest_first()
        {
            var matches = JArray.Parse(@"[
              {""id"": ""m2"", ""entrants"": [{""team_id"": ""t1""}, {""team_id"": ""t2""}]},
              {""id"": ""m1"", ""entrants"": [{""team_id"": ""t2""}, {""team_id"": ""t3""}]},
              {""id"": ""m0"", ""entrants"": []}]");
            var instances = new Dictionary<string, JArray>
            {
                ["m2"] = JArray.Parse(@"[{""id"": ""i20"", ""status"": ""cancelled""}, {""id"": ""i21"", ""status"": ""running""}]"),
                ["m1"] = JArray.Parse(@"[{""id"": ""i10"", ""status"": ""finished""}, {""id"": ""i11"", ""status"": ""open""}]"),
            };
            var names = new Dictionary<string, string> { ["t1"] = "Bloodaxe Athletic", ["t2"] = "Gondival United" };
            var rows = MatchList.Rows(matches, instances, names);
            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual("i21", rows[0].InstanceId);
            Assert.AreEqual("Bloodaxe Athletic", rows[0].Home);
            Assert.IsFalse(rows[0].Replay);
            Assert.AreEqual("i10", rows[1].InstanceId);
            Assert.AreEqual("Away", rows[1].Away, "a Team it cannot name");
            Assert.IsTrue(rows[1].Replay);
            StringAssert.EndsWith("replay", rows[1].Caption);
            Assert.AreEqual(0, MatchList.Rows(null, instances, names).Count);
        }

        // UP23 (kam: "Whoever may watch 2D"; "postMessage"): the page's message of its own type with
        // a token is the credential; any other message is none
        [Test]
        public void the_pages_message_with_a_token_is_the_credential_and_no_other_is()
        {
            var c = PageCredential.Parse(@"{""type"": ""vexus-credential"", ""token"": ""t0k"", ""instance"": ""i1"", ""replay"": true}");
            Assert.IsNotNull(c);
            Assert.AreEqual("t0k", c.Token);
            Assert.AreEqual("i1", c.Instance);
            Assert.IsTrue(c.Replay);
            var bare = PageCredential.Parse(@"{""type"": ""vexus-credential"", ""token"": ""t0k""}");
            Assert.IsNull(bare.Instance, "a token alone: the list to pick from");
            Assert.IsFalse(bare.Replay);
            Assert.IsNull(PageCredential.Parse(@"{""type"": ""other"", ""token"": ""t0k""}"));
            Assert.IsNull(PageCredential.Parse(@"{""type"": ""vexus-credential""}"));
            Assert.IsNull(PageCredential.Parse("not json"));
            Assert.IsNull(PageCredential.Parse(@"[1, 2]"));
            // (kam: the viewer's own score strip shown or hidden by its page)
            Assert.AreEqual(false, PageCredential.HudOf(@"{""type"": ""vexus-stadium-options"", ""hud"": false}"));
            Assert.AreEqual(true, PageCredential.Parse(@"{""type"": ""vexus-credential"", ""token"": ""t"", ""hud"": true}").Hud);
            Assert.IsNull(PageCredential.HudOf(@"{""type"": ""vexus-stadium-options""}"));
            Assert.IsNull(PageCredential.HudOf(@"{""type"": ""other"", ""hud"": false}"));
            // (kam: "also for the referee decision, and mini pitch": each its own switch)
            var each = @"{""type"": ""vexus-stadium-options"", ""scoreboard"": false, ""radar"": true}";
            Assert.AreEqual(false, PageCredential.Option(each, "scoreboard"));
            Assert.AreEqual(true, PageCredential.Option(each, "radar"));
            Assert.IsNull(PageCredential.Option(each, "decisions"), "not said: left as it is");
        }

        // kam, 2026-12-12: "show the A7 or B3 next to the player in both views, in drill mode
        // only": the page's options say `labels` true for a drill; an options message without it
        // says no; the credential and any other message leave it as it is
        [Test]
        public void the_players_labels_are_drawn_only_when_the_pages_options_say_labels()
        {
            Assert.IsTrue(PageCredential.LabelsOf(@"{""type"": ""vexus-stadium-options"", ""labels"": true}", false));
            Assert.IsFalse(PageCredential.LabelsOf(@"{""type"": ""vexus-stadium-options"", ""labels"": false}", true));
            Assert.IsFalse(PageCredential.LabelsOf(@"{""type"": ""vexus-stadium-options"", ""radar"": false}", true),
                "absent from the options: no labels");
            Assert.IsFalse(PageCredential.LabelsOf(@"{""type"": ""vexus-stadium-options"", ""labels"": ""yes""}", true));
            Assert.IsTrue(PageCredential.LabelsOf(@"{""type"": ""vexus-credential"", ""token"": ""t""}", true),
                "the credential after the options leaves them");
            Assert.IsTrue(PageCredential.LabelsOf(@"{""type"": ""other"", ""labels"": false}", true));
            Assert.IsFalse(PageCredential.LabelsOf("not json", false));
        }

        // kam, 2026-12-12: "i didnt mean to draw a circle on hte mini pitch aroudn the selected
        // player. i meant on the pitch itself": the page's options name the held drill's Actor
        // ringed at its feet; options without it ring none; the credential leaves it
        [Test]
        public void the_held_drills_inspected_actor_is_ringed_as_the_pages_options_say()
        {
            Assert.AreEqual("a-7", PageCredential.RingedOf(@"{""type"": ""vexus-stadium-options"", ""ringed"": ""a-7""}", null));
            Assert.IsNull(PageCredential.RingedOf(@"{""type"": ""vexus-stadium-options"", ""ringed"": null}", "a-7"));
            Assert.IsNull(PageCredential.RingedOf(@"{""type"": ""vexus-stadium-options"", ""labels"": true}", "a-7"));
            Assert.AreEqual("a-7", PageCredential.RingedOf(@"{""type"": ""vexus-credential"", ""token"": ""t""}", "a-7"));
        }

        // kam, 2026-12-12: "i see on the mini-ptch tht the ball is out o the goal area when rewinding
        // back, but the 3d viewer doest show it": the tick the page shows while held, by its version
        [Test]
        public void the_held_drills_tick_shown_is_the_pages_options_shown()
        {
            Assert.AreEqual(412L, PageCredential.ShownOf(@"{""type"": ""vexus-stadium-options"", ""shown"": 412}", null));
            Assert.IsNull(PageCredential.ShownOf(@"{""type"": ""vexus-stadium-options"", ""shown"": null}", 412));
            Assert.IsNull(PageCredential.ShownOf(@"{""type"": ""vexus-stadium-options"", ""labels"": true}", 412));
            Assert.AreEqual(412L, PageCredential.ShownOf(@"{""type"": ""vexus-credential"", ""token"": ""t""}", 412));
        }

        // kam, 2026-12-12: "show the A7 or B3 next to the player": the side and the number, as the
        // 2D view's playerLabel; nothing for one with no side
        [Test]
        public void a_players_label_is_its_side_and_number()
        {
            Assert.AreEqual("A7", ViewerLabels.PlayerLabel("A", 7));
            Assert.AreEqual("B3", ViewerLabels.PlayerLabel("B", 3));
            Assert.AreEqual("", ViewerLabels.PlayerLabel(null, 7));
            Assert.AreEqual("", ViewerLabels.PlayerLabel("", 7));
        }

        // kam, 2026-12-12: "when hover over the playr ... must show the name, the side (A/B) and
        // the number of the player like a tooltip": the 2D view's hoverText word for word
        [Test]
        public void the_pointer_on_a_player_shows_its_name_side_and_number_and_on_an_official_its_name_and_kind()
        {
            Assert.AreEqual("Ada Lovelace\nside A · number 7", ViewerLabels.HoverText("Ada Lovelace", "A7", "player"));
            Assert.AreEqual("side B · number 10", ViewerLabels.HoverText(null, "B10", "player"), "no name: the side and number alone");
            Assert.AreEqual("side B · number 10", ViewerLabels.HoverText("", "B10", "player"));
            Assert.AreEqual("Pierluigi Collina\nreferee", ViewerLabels.HoverText("Pierluigi Collina", "", "referee"));
            Assert.AreEqual("assistant_referee", ViewerLabels.HoverText(null, "", "assistant_referee"));
        }

        // the tooltip's player: the body whose line on the screen, feet to head, is nearest the
        // pointer, within the radius; none farther
        /// <summary>kam, 2026-12-17: "the settings tab is both applied to 2d and 3d": what stands over a
        /// player's head by the page's numbers and names.</summary>
        [Test]
        public void what_stands_over_a_players_head_follows_the_pages_settings()
        {
            Assert.AreEqual("", ViewerLabels.OverHead("A7", "Harris", false, false));
            Assert.AreEqual("A7", ViewerLabels.OverHead("A7", "Harris", true, false));
            Assert.AreEqual("Harris", ViewerLabels.OverHead("A7", "Harris", false, true));
            Assert.AreEqual("A7 Harris", ViewerLabels.OverHead("A7", "Harris", true, true));
            Assert.AreEqual("A7", ViewerLabels.OverHead("A7", null, true, true));
            Assert.IsTrue(PageCredential.Option(@"{""type"": ""vexus-stadium-options"", ""clouds"": true}", "clouds") == true);
            Assert.IsNull(PageCredential.Option(@"{""type"": ""vexus-stadium-options""}", "names"));
        }

        [Test]
        public void the_pointer_picks_the_nearest_body_on_the_screen_within_its_radius()
        {
            var bodies = new List<(float footX, float footY, float headX, float headY)>
            {
                (100f, 300f, 100f, 200f),
                (130f, 300f, 130f, 200f),
                (400f, 300f, 400f, 300f),
            };
            Assert.AreEqual(0, PointerPick.Nearest(bodies, 104f, 250f, 14f), "beside the first's chest");
            Assert.AreEqual(1, PointerPick.Nearest(bodies, 120f, 210f, 14f), "nearer the second");
            Assert.AreEqual(0, PointerPick.Nearest(bodies, 100f, 190f, 14f), "just over the first's head");
            Assert.AreEqual(-1, PointerPick.Nearest(bodies, 100f, 170f, 14f), "too far over its head");
            Assert.AreEqual(2, PointerPick.Nearest(bodies, 405f, 305f, 14f), "a body seen end on, a point");
            Assert.AreEqual(-1, PointerPick.Nearest(bodies, 250f, 250f, 14f), "between them all, none");
            Assert.AreEqual(-1, PointerPick.Nearest(null, 100f, 250f, 14f));
        }
    }
}
