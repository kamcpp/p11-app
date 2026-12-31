// The p11-app's pages build with the web site's look (step 1.6.5): its images found, its flags as the web's.
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

public class AppPageTests
{
    [Test]
    public void TheBrandAndTheFlagsAreThere()
    {
        Assert.IsNotNull(Resources.Load<Texture2D>("P11/wordmark"), "the wordmark");
        Assert.IsNotNull(Resources.Load<Texture2D>("P11/mark"), "the mark, a Bot's flag");
        Assert.IsNotNull(Resources.Load<Texture2D>("P11/Flags/nl"), "a country's flag");
        Assert.IsNotNull(Resources.Load<StyleSheet>("P11/App"), "the look");
        Assert.IsNotNull(Resources.Load<ThemeStyleSheet>("P11/P11Theme"), "the theme");
    }

    [Test]
    public void ATeamsFlagIsItsClubsDesignElseItsCountrysElseABotsMark()
    {
        var bot = TeamFlag.Of(null, null, true);
        Assert.AreEqual(Resources.Load<Texture2D>("P11/mark"), bot.style.backgroundImage.value.texture);
        var country = TeamFlag.Of("NL", null, false);
        Assert.AreEqual(Resources.Load<Texture2D>("P11/Flags/nl"), country.style.backgroundImage.value.texture);
        var design = TeamFlag.Of("NL", "{\"background\":\"#d00000\",\"emblem\":\"star\"}", false);
        Assert.AreEqual(new Color(0xd0 / 255f, 0, 0), design.style.backgroundColor.value);
        Assert.IsInstanceOf<Label>(TeamFlag.Of("XX", null, false), "an unknown country by its code");
    }

    [Test]
    public void TheSignInPageBuilds()
    {
        var page = new SignInPage(null, "http://localhost:58080");
        Assert.AreEqual(2, page.Query<TextField>().ToList().Count, "the login, the password");
        var server = page.Q<DropdownField>();
        Assert.AreEqual("http://localhost:58080", server.value);
        CollectionAssert.Contains(server.choices, P11App.LocalServer, "the local stack among the choices");
    }

    /// <summary>The viewer's bar with this one button, its glyph in it, bound to the overlay.</summary>
    static Button Tool(ViewerOverlay overlay, string name)
    {
        var bar = new VisualElement();
        var tool = new Button { name = name };
        tool.Add(new VisualElement());
        bar.Add(tool);
        overlay.BindTools(bar);
        return tool;
    }

    [Test]
    public void AClickOutsideTheStatisticsClosesThem()
    {
        var overlay = new ViewerOverlay(() => null);
        var tool = Tool(overlay, "viewer-statistics");
        var panel = overlay.Q(className: "stats-panel");
        bool Open() => panel.style.display == DisplayStyle.Flex;
        overlay.ToggleStatistics();
        overlay.CloseStatisticsOutside(panel[0]);
        Assert.IsTrue(Open(), "a click on them");
        overlay.CloseStatisticsOutside(tool[0]);
        Assert.IsTrue(Open(), "their button toggles them itself");
        overlay.CloseStatisticsOutside(overlay.Q(className: "events-panel"));
        Assert.IsFalse(Open(), "a click on another panel");
        overlay.ToggleStatistics();
        overlay.CloseStatisticsOutside(null);
        Assert.IsFalse(Open(), "a tap on the stadium");
    }

    [Test]
    public void MonitoringShowsTheCallsOfASideAndClosesWithAClickOutside()
    {
        var overlay = new ViewerOverlay(() => null);
        var tool = Tool(overlay, "viewer-monitoring");
        var panel = overlay.Q(className: "monitoring-panel");
        bool Open() => panel.style.display == DisplayStyle.Flex;
        Assert.IsFalse(Open() || overlay.HasMonitoring, "none to show");
        overlay.ToggleMonitoring();
        overlay.ShowMonitoring(("Kam FC", new P11.Protocol.SideMonitoring { Calls = 12, Answered = 9 }), ("Bot", null));
        var texts = panel.Query<Label>().ToList().ConvertAll(l => l.text);
        CollectionAssert.Contains(texts, "Kam FC");
        CollectionAssert.Contains(texts, "9 (75%)");
        CollectionAssert.DoesNotContain(texts, "Bot");
        overlay.CloseStatisticsOutside(panel[0]);
        Assert.IsTrue(Open(), "a click on it");
        overlay.CloseStatisticsOutside(tool[0]);
        Assert.IsTrue(Open(), "its button toggles it itself");
        overlay.CloseStatisticsOutside(new Button());
        Assert.IsFalse(Open(), "the Statistics take its place");
        overlay.ToggleMonitoring();
        overlay.CloseStatisticsOutside(null);
        Assert.IsFalse(Open(), "a tap on the stadium");
    }

    [Test]
    public void TheViewersOverlayBuildsItsSettingsKeptPerAccount()
    {
        const string account = "p11-app-tests";
        ViewerSettings.Store = new P11.Protocol.MemoryTokenStore();
        // the defaults (kam): Stamina, Condition, the calls and numbers shown, names not
        ViewerSettings.Load(account);
        Assert.AreEqual((true, true, false), (ViewerContext.Stamina, ViewerContext.Numbers, ViewerContext.Names));
        Assert.AreEqual((true, false), (ViewerContext.Condition, ViewerContext.Clouds), "the Condition bars shown, the calls not (kam)");
        var overlay = new ViewerOverlay(() => null);
        overlay.Open(new P11.Protocol.MatchInfo { HomeName = "Kam FC", AwayName = "Bot", HomeCountry = "NL" }, true);
        overlay.ToggleSettings(account);
        var toggles = overlay.Query<Toggle>().ToList();
        Assert.AreEqual(14, toggles.Count, "Stamina bars, Condition bars, calls, shirt numbers, names, the scoreboard, " +
            "see-through, sound, circles, mini pitch, decisions, ball height, labels, the Director");
        Assert.AreEqual((false, true, true, true, false),
            (ViewerContext.Circles, ViewerContext.Radar, ViewerContext.Decisions, ViewerContext.BallHeight, ViewerContext.Labels),
            "as they were, the circles off (kam: \"the circles are off by default\")");
        // the camera and the look, each a choice among several (P11 ADR-0341)
        var choices = overlay.Query<DropdownField>().ToList();
        Assert.AreEqual(2, choices.Count, "the camera, the look");
        Assert.AreEqual((0, false, "daylight"), (ViewerContext.CameraView, ViewerContext.Director, ViewerContext.Look),
            "by default the broadcast camera, no Director, daylight as the stadium starts");
        ViewerSettings.Set(account, "camera", "3");
        ViewerSettings.Set(account, "look", "night");
        ViewerContext.CameraView = 0;
        ViewerContext.Look = "daylight";
        ViewerSettings.Load(account);
        Assert.AreEqual((3, "night"), (ViewerContext.CameraView, ViewerContext.Look), "the choices kept for the account");
        ViewerSettings.Set(account, "names", true);
        Assert.IsTrue(ViewerContext.Names, "shown at once");
        ViewerContext.Names = false;
        ViewerSettings.Load(account);
        Assert.IsTrue(ViewerContext.Names, "kept for the account");
        // another User on the same device: its own set, the defaults
        ViewerSettings.Load("another-account");
        Assert.IsFalse(ViewerContext.Names, "each account's set apart");
        ViewerSettings.Set(account, "board", false);
        ViewerSettings.Load(account);
        Assert.AreEqual((true, false), (ViewerContext.Names, ViewerContext.BoardShown), "the whole set kept");
    }

    [Test]
    public void AChoiceInADropdownsListIsNoClickOutsideItsMenu()
    {
        // (kam: a click outside Settings or Commands closes it; a dropdown's list is drawn apart from its menu, so a
        // choice picked there must not close the menu it belongs to)
        var menu = new VisualElement();
        var inside = new Label();
        menu.Add(inside);
        var list = new VisualElement();
        list.AddToClassList("unity-base-dropdown");
        var item = new Label();
        list.Add(item);
        Assert.IsTrue(ViewerOverlay.Within(inside, menu), "in the menu");
        Assert.IsTrue(ViewerOverlay.Within(item, menu), "in a dropdown's open list");
        Assert.IsFalse(ViewerOverlay.Within(new Label(), menu), "elsewhere: outside");
        Assert.IsFalse(ViewerOverlay.Within(null, menu), "the stadium: outside");
    }
}
