using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>What stands over the Players' heads, in the app's layer under its panels (P11 todo 2.6i).</summary>
public class PlayerTagsLayerTests
{
    GameObject host;
    PanelSettings settings;
    RenderTexture texture;
    VisualElement root;
    PlayerTagsLayer layer;

    [SetUp]
    public void Open()
    {
        host = new GameObject("Tags test") { hideFlags = HideFlags.HideAndDontSave };
        settings = ScriptableObject.CreateInstance<PanelSettings>();
        P11Design.Configure(settings);
        settings.targetTexture = texture = new RenderTexture(Screen.width, Screen.height, 24);
        settings.scaleMode = PanelScaleMode.ConstantPixelSize;
        settings.clearColor = true;
        settings.colorClearValue = new Color(.2f, .45f, .2f);
        var document = host.AddComponent<UIDocument>();
        document.panelSettings = settings;
        root = document.rootVisualElement;
        root.style.flexGrow = 1;
        P11Design.Apply(root);
        root.Add(layer = new PlayerTagsLayer());
    }

    [TearDown]
    public void Close()
    {
        Object.DestroyImmediate(host);
        Object.DestroyImmediate(settings);
        Object.DestroyImmediate(texture);
    }

    static string[] Read(VisualElement of) => of.Query<Label>().ToList()
        .Where(l => l.resolvedStyle.display == DisplayStyle.Flex && l.parent.resolvedStyle.display == DisplayStyle.Flex)
        .Select(l => l.text).ToArray();

    [UnityTest]
    public IEnumerator ALabelStandsOnItsPlaceAndGoesWhenItsPlayerDoes()
    {
        var at = new Vector2(Screen.width / 2f, Screen.height / 2f);
        layer.Begin();
        layer.Put(at, "B6", "Mine!", "won", 1f);
        layer.Put(at + new Vector2(80f, 0f), "B7", null, null, 1f);
        layer.End();
        yield return null;
        yield return null;
        CollectionAssert.AreEqual(new[] { "won", "Mine!", "B6", "B7" }, Read(layer));
        var label = layer.Query<Label>().ToList().First(l => l.text == "B6");
        Assert.AreEqual(at.x, label.worldBound.center.x, 1f, "over its Player");
        Assert.AreEqual(at.y - 3f, label.worldBound.yMax, 1.5f, "on its bars");
        layer.Begin();
        layer.Put(at, "B6", null, null, 1f);
        layer.End();
        yield return null;
        CollectionAssert.AreEqual(new[] { "B6" }, Read(layer));
        layer.Empty();
        yield return null;
        Assert.IsEmpty(Read(layer));
    }

    [UnityTest]
    public IEnumerator APanelOverALabelHidesItAndTakesThePointer()
    {
        var at = new Vector2(Screen.width / 2f, Screen.height / 2f);
        layer.Begin();
        layer.Put(at, "B6", null, null, 2f);
        layer.End();
        layer.Tooltip(at, "Harris\nside B · number 6", 1f);
        yield return null;
        yield return null;
        Assert.IsNull(root.panel.Pick(at - new Vector2(0f, 10f)), "a label takes no pointer from the stadium");
        var panel = new VisualElement();
        panel.style.position = Position.Absolute;
        panel.style.left = panel.style.top = panel.style.right = panel.style.bottom = 0;
        panel.style.backgroundColor = Color.blue;
        root.Add(panel);
        yield return null;
        yield return null;
        var read = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
        var before = RenderTexture.active;
        RenderTexture.active = texture;
        read.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        RenderTexture.active = before;
        var seen = read.GetPixels32();
        Object.DestroyImmediate(read);
        Assert.IsTrue(seen.All(p => p.r == seen[0].r && p.g == seen[0].g && p.b == seen[0].b), "only the panel is seen");
        Assert.AreEqual(panel, root.panel.Pick(at));
    }
}
