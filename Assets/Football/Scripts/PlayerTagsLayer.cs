using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>What stands over the Players' heads (labels, sayings, short words) and the pointer's tooltip, drawn in the app's own
/// layers: over the stadium and under every panel (kam: "when Commands is opened, the labels are not rendered in the
/// background"). Unity's older GUI drew them over any panel. Places are given in screen pixels from the top left.</summary>
public sealed class PlayerTagsLayer : VisualElement
{
    /// <summary>The app's, which the stadium's script fills; null without the app.</summary>
    public static PlayerTagsLayer Shown;

    /// <summary>A holder's size: its bottom middle is the place it stands on.</summary>
    const float HolderWidth = 400f, HolderHeight = 200f;
    static readonly Color LabelBack = new Color(0f, 0f, 0f, .55f);
    /// <summary>A cloud's white, a little see-through so the play behind it shows, and its words' dark.</summary>
    static readonly Color CloudColor = new Color(1f, 1f, 1f, .82f), CloudWords = new Color(.08f, .09f, .12f, 1f);
    /// <summary>A short word's amber box (how a tackle ended, "exhausted") and its dark letters (P11 ADR-0368).</summary>
    static readonly Color WordColor = new Color(.96f, .72f, .2f, .92f), WordLetters = new Color(.08f, .08f, .1f, 1f);
    static readonly Color TipColor = new Color(.12f, .12f, .12f, .9f);

    /// <summary>One Player's: from the top its word, its cloud with the cloud's tail, its label.</summary>
    sealed class Tag
    {
        public readonly VisualElement Holder = new VisualElement();
        public readonly Label Word, Cloud, Name;
        public readonly VisualElement Tail = new VisualElement(), Tip = new VisualElement();
        public float Scale;

        public Tag()
        {
            Holder.pickingMode = PickingMode.Ignore;
            Holder.usageHints = UsageHints.DynamicTransform;
            var s = Holder.style;
            s.position = Position.Absolute;
            s.left = -HolderWidth / 2f;
            s.top = -HolderHeight;
            s.width = HolderWidth;
            s.height = HolderHeight;
            s.alignItems = Align.Center;
            s.justifyContent = Justify.FlexEnd;
            Word = Text(WordColor, WordLetters);
            Cloud = Text(CloudColor, CloudWords);
            Name = Text(LabelBack, Color.white);
            foreach (var t in new[] { Tail, Tip })
            {
                t.pickingMode = PickingMode.Ignore;
                t.style.backgroundColor = CloudColor;
                t.style.flexShrink = 0;
            }
            Holder.Add(Word);
            Holder.Add(Cloud);
            Holder.Add(Tail);
            Holder.Add(Tip);
            Holder.Add(Name);
        }

        public void Sized(float scale)
        {
            if (Mathf.Approximately(Scale, scale)) return;
            Scale = scale;
            Size(Word, 11f, 5f, 1f);
            Size(Cloud, 11f, 6f, 2f);
            Size(Name, 12f, 3f, 0f);
            Word.style.marginBottom = 4f * scale;
            Name.style.marginBottom = 3f * scale;
            Tail.style.width = 6f * scale;
            Tail.style.height = 4f * scale;
            Tip.style.width = 3f * scale;
            Tip.style.height = 3f * scale;
            Tip.style.marginBottom = scale;
        }

        void Size(Label l, float font, float side, float over)
        {
            l.style.fontSize = font * Scale;
            l.style.paddingLeft = l.style.paddingRight = side * Scale;
            l.style.paddingTop = l.style.paddingBottom = over * Scale;
        }
    }

    readonly List<Tag> tags = new List<Tag>();
    readonly Label tipLabel;
    int used;

    public PlayerTagsLayer()
    {
        name = "player-tags";
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        style.left = style.top = style.right = style.bottom = 0;
        style.overflow = Overflow.Hidden;
        tipLabel = Text(TipColor, Color.white);
        tipLabel.name = "player-tooltip";
        tipLabel.style.position = Position.Absolute;
        tipLabel.style.unityTextAlign = TextAnchor.UpperLeft;
        tipLabel.style.unityFontStyleAndWeight = FontStyle.Normal;
        tipLabel.style.display = DisplayStyle.None;
        Add(tipLabel);
    }

    /// <summary>The app's units in a screen pixel.</summary>
    float Units => layout.width > 0f && Screen.width > 0 ? layout.width / Screen.width : 1f;

    /// <summary>A moment's tags begin.</summary>
    public void Begin() => used = 0;

    /// <summary>One Player's, standing on `at`; what is empty is left out.</summary>
    public void Put(Vector2 at, string label, string saying, string word, float scale)
    {
        if (string.IsNullOrEmpty(label) && string.IsNullOrEmpty(saying) && string.IsNullOrEmpty(word)) return;
        if (used == tags.Count)
        {
            var made = new Tag();
            tags.Add(made);
            Insert(used, made.Holder);
        }
        var tag = tags[used++];
        float units = Units;
        tag.Sized(scale * units);
        bool says = Say(tag.Cloud, saying);
        Show(tag.Tail, says);
        Show(tag.Tip, says);
        Say(tag.Name, label);
        Say(tag.Word, word);
        Show(tag.Holder, true);
        var place = at * units;
        tag.Holder.style.translate = new Translate(place.x, place.y);
        Inside(tag.Cloud, place.x);
        Inside(tag.Word, place.x);
    }

    /// <summary>The tags not put since <see cref="Begin"/> go; the tooltip too, until it is put.</summary>
    public void End()
    {
        for (int i = used; i < tags.Count; i++) Show(tags[i].Holder, false);
        Show(tipLabel, false);
    }

    /// <summary>The tooltip beside the pointer, kept on the screen.</summary>
    public void Tooltip(Vector2 pointer, string text, float scale)
    {
        float units = Units, s = scale * units;
        if (!Say(tipLabel, text)) return;
        tipLabel.style.fontSize = 12f * s;
        tipLabel.style.paddingLeft = tipLabel.style.paddingRight = 8f * s;
        tipLabel.style.paddingTop = tipLabel.style.paddingBottom = 5f * s;
        var at = pointer * units;
        var size = tipLabel.layout.size;
        float w = float.IsNaN(size.x) ? 0f : size.x, h = float.IsNaN(size.y) ? 0f : size.y;
        float x = Mathf.Min(at.x + 14f * s, layout.width - w - 4f), y = at.y + 18f * s;
        if (y + h > layout.height - 4f) y = at.y - h - 8f * s;
        tipLabel.style.translate = new Translate(x, y);
    }

    /// <summary>None shown.</summary>
    public void Empty()
    {
        Begin();
        End();
    }

    /// <summary>A box about `middle` moved to stay on the screen.</summary>
    void Inside(VisualElement box, float middle)
    {
        float half = box.layout.width / 2f, by = 0f;
        if (!float.IsNaN(half) && half > 0f && layout.width > 2f * half + 4f)
            by = Mathf.Clamp(middle, half + 2f, layout.width - half - 2f) - middle;
        box.style.translate = new Translate(by, 0f);
    }

    static bool Say(Label l, string text)
    {
        bool any = !string.IsNullOrEmpty(text);
        if (any && l.text != text) l.text = text;
        Show(l, any);
        return any;
    }

    static void Show(VisualElement e, bool shown)
    {
        var display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        if (e.style.display != display) e.style.display = display;
    }

    static Label Text(Color back, Color letters)
    {
        var l = new Label { pickingMode = PickingMode.Ignore };
        l.style.backgroundColor = back;
        l.style.color = letters;
        l.style.unityFontStyleAndWeight = FontStyle.Bold;
        l.style.unityTextAlign = TextAnchor.MiddleCenter;
        l.style.whiteSpace = WhiteSpace.NoWrap;
        l.style.flexShrink = 0;
        l.style.marginLeft = l.style.marginRight = l.style.marginTop = l.style.marginBottom = 0;
        return l;
    }
}
