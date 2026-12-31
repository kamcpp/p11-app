using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using P11.Protocol;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>A text for Jev in a Match's Commands (P11 todo 2.9b).</summary>
public class PlayerTextsTests
{
    GameObject host;
    PanelSettings settings;
    RenderTexture texture;
    VisualElement root;

    [SetUp]
    public void Open()
    {
        host = new GameObject("Texts test") { hideFlags = HideFlags.HideAndDontSave };
        settings = ScriptableObject.CreateInstance<PanelSettings>();
        P11Design.Configure(settings);
        settings.targetTexture = texture = new RenderTexture(340, 520, 24);
        settings.scaleMode = PanelScaleMode.ConstantPixelSize;
        var document = host.AddComponent<UIDocument>();
        document.panelSettings = settings;
        root = document.rootVisualElement;
        P11Design.Apply(root);
    }

    [TearDown]
    public void Close()
    {
        Object.DestroyImmediate(host);
        Object.DestroyImmediate(settings);
        Object.DestroyImmediate(texture);
    }

    static void Press(Button b)
    {
        using var submit = NavigationSubmitEvent.GetPooled();
        submit.target = b;
        b.SendEvent(submit);
    }

    [UnityTest]
    public IEnumerator ATextGoesToThePlayerChosenForAsLongAsChosen()
    {
        var squad = new List<PlayerOut>
        {
            new PlayerOut { Id = "a", FirstName = "Finn", LastName = "Janssen", ShirtNumber = 2, RoleId = "center_back" },
            new PlayerOut { Id = "b", FirstName = "Bram", LastName = "Visser", ShirtNumber = 7, RoleId = "winger" },
        };
        var now = new List<PlayerText> { new PlayerText { PlayerId = "b", Text = "Shoot", Lasts = TextLasts.Half } };
        var sent = new List<PlayerText>();
        var part = new PlayerTexts.InMatch(squad, p => (1f, 1f), () => now, t => { sent.Add(t); return Task.CompletedTask; });
        root.Add(part);
        yield return null;
        var send = part.Query<Button>().ToList().Last();
        Press(send);
        yield return null;
        Assert.IsEmpty(sent, "nobody chosen");

        void Choose(int n)
        {
            Press(part.Q<Button>("player-pick-player"));
            Press(part.Q(className: "player-pick-list").Query<Button>().ToList()[n]);
        }
        var text = part.Q<TextField>("player-text");
        var lasts = part.Q<DropdownField>("text-lasts");
        Choose(1);
        yield return null;
        Assert.AreEqual(("Shoot", "This half"), (text.value, lasts.value), "the one that counts now");
        text.value = "Cross early, and shoot when nobody is near you";
        lasts.value = "2 minutes";
        yield return null;
        Press(send);
        yield return null;
        var told = sent.Single();
        Assert.AreEqual(("b", "Cross early, and shoot when nobody is near you", TextLasts.Mid), (told.PlayerId, told.Text, told.Lasts));
        Assert.AreEqual(PlayerTexts.Longest, text.maxLength);
        for (int i = 0; i < 5; i++) yield return null;
        foreach (var e in part.Query<VisualElement>().ToList().Where(e => e is Label || e is TextField || e is Button))
            Assert.LessOrEqual(e.worldBound.xMax, 340f, e.name + " inside the panel");
        Assert.GreaterOrEqual(text.layout.height, 64f, "room for some lines");
        //DUMP
        Choose(0);
        yield return null;
        Assert.AreEqual(("", "1 minute"), (text.value, lasts.value), "none yet");
    }
}
