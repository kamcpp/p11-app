using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>The cards a substitution's Players are chosen from (P11 todo 2.6l).</summary>
public class PlayerPickTests
{
    GameObject host;
    PanelSettings settings;
    RenderTexture texture;
    VisualElement root;

    [SetUp]
    public void Open()
    {
        host = new GameObject("Pick test") { hideFlags = HideFlags.HideAndDontSave };
        settings = ScriptableObject.CreateInstance<PanelSettings>();
        P11Design.Configure(settings);
        settings.targetTexture = texture = new RenderTexture(320, 480, 24);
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
    public IEnumerator ACardShowsNumberRoleStaminaAndConditionAndIsChosen()
    {
        var squad = new List<PlayerOut>
        {
            new PlayerOut { Id = "a", FirstName = "Finn", LastName = "Janssen", ShirtNumber = 2, RoleId = "center_back" },
            new PlayerOut { Id = "b", FirstName = "Maximiliano", LastName = "Van Leeuwen-Rodriguez", ShirtNumber = 14, RoleId = "defensive_midfielder" },
        };
        float stamina = .78f;
        var pick = new PlayerPick("Off", squad, p => p.Id == "a" ? (stamina, .39f) : ((float?)null, (float?)0f));
        root.Add(pick);
        yield return null;
        Assert.IsNull(pick.Chosen);
        Assert.IsFalse(pick.Open);
        var head = pick.Q<Button>("player-pick-off");
        Press(head);
        yield return null;
        Assert.IsTrue(pick.Open);
        var cards = pick.Q(className: "player-pick-list").Query<Button>().ToList();
        string[] Read(VisualElement card) => card.Query<Label>().ToList().Select(l => l.text).ToArray();
        CollectionAssert.AreEqual(new[] { "2", "Finn Janssen", "Center back", "Stamina", "78%", "Condition", "39%" }, Read(cards[0]));
        CollectionAssert.AreEqual(new[] { "14", "Maximiliano Van Leeuwen-Rodriguez", "Defensive midfielder", "Stamina", "–", "Condition", "0%" }, Read(cards[1]));
        Assert.LessOrEqual(cards[0].layout.height, 40f, "low");
        foreach (var card in cards)
            foreach (var part in card.Query<Label>().ToList())
                Assert.IsTrue(card.worldBound.Contains(part.worldBound.min + Vector2.one) && card.worldBound.Contains(part.worldBound.max - Vector2.one),
                    part.text + " inside its card");
        Press(cards[0]);
        yield return null;
        Assert.AreEqual("a", pick.Chosen.Id);
        Assert.IsFalse(pick.Open);
        CollectionAssert.IsSubsetOf(new[] { "2", "Finn Janssen", "78%" }, Read(head));
        stamina = .5f;
        pick.Refresh();
        CollectionAssert.Contains(Read(head), "50%");
        Assert.AreEqual("a", new PlayerPick("Off", squad, p => (1f, 1f), "a").Chosen.Id, "kept when drawn again");
        Assert.IsNull(new PlayerPick("Off", squad, p => (1f, 1f), "gone").Chosen);
    }
}
