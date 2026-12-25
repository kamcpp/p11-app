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
        Assert.AreEqual(3, page.Query<TextField>().ToList().Count, "the server, the login, the password");
        Assert.AreEqual("http://localhost:58080", page.Q<TextField>().value);
    }
}
