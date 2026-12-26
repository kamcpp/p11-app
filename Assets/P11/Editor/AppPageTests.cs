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

    [Test]
    public void TheViewersOverlayBuildsItsSettingsKeptPerAccount()
    {
        const string account = "p11-app-tests";
        ViewerSettings.Store = new P11.Protocol.MemoryTokenStore();
        // the defaults (kam): Stamina, Condition, the calls and numbers shown, names not
        ViewerSettings.Load(account);
        Assert.AreEqual((true, true, false), (ViewerContext.Stamina, ViewerContext.Numbers, ViewerContext.Names));
        Assert.AreEqual((true, true), (ViewerContext.Condition, ViewerContext.Clouds), "the Condition bars and calls shown");
        var overlay = new ViewerOverlay(() => null);
        overlay.Open(new P11.Protocol.MatchInfo { HomeName = "Kam FC", AwayName = "Bot", HomeCountry = "NL" }, true);
        overlay.ToggleSettings(account);
        var toggles = overlay.Query<Toggle>().ToList();
        Assert.AreEqual(14, toggles.Count, "Stamina bars, Condition bars, calls, shirt numbers, names, the scoreboard, " +
            "see-through, sound, circles, mini pitch, decisions, ball height, labels, the Director");
        Assert.AreEqual((true, true, true, true, false),
            (ViewerContext.Circles, ViewerContext.Radar, ViewerContext.Decisions, ViewerContext.BallHeight, ViewerContext.Labels),
            "the circles on by default, the rest as they were (P11 ADR-0342)");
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
}
