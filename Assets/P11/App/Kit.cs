// Shared UI Toolkit controls and formatting.
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using P11.Protocol;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>The web's little formatters.</summary>
public static class Fmt
{
    public static string Tokens(long n) => n.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture) + (n == 1 ? " Token" : " Tokens");
    /// <summary>A number short enough for a phone's top bar: "9,850", "12.3K", "1.4M", always rounded down.</summary>
    public static string Brief(long n)
    {
        var c = System.Globalization.CultureInfo.InvariantCulture;
        if (n < 10_000) return n.ToString("#,0", c);
        return n < 1_000_000 ? (n / 100 / 10m).ToString("0.#", c) + "K" : (n / 100_000 / 10m).ToString("0.#", c) + "M";
    }
    public static string Pct(double x) => $"{Math.Round(x * 100)}%";
    // Rounding must not present a tired player as eligible at the 10% boundary.
    public static string Condition(double x) => x < 0.1 && Math.Round(x * 100) == 10 ? "<10%" : Pct(x);
    /// <summary>A measure carried as a string of billionths (P11 ADR-0367: "823000000" is 0.823, "67000000000" is
    /// 67), as a number; what is not one reads as 0.</summary>
    public static double Billionths(object carried) => carried switch
    {
        string s when long.TryParse(s.Trim(), System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out var n) => n / 1e9,
        JValue v when v.Type == JTokenType.String => Billionths((string)v),
        JValue v when v.Type is JTokenType.Integer or JTokenType.Float => (double)v,
        double d => d,
        _ => 0,
    };
    // The REST decoder can return UTC timestamps without their trailing Z. Match the watch feed.
    internal static bool ServerTime(string raw, out DateTimeOffset time) =>
        DateTimeOffset.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out time);

    public static string LocalTime(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || !raw.Contains(":")) return raw;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        return ServerTime(raw, out var time)
            ? time.ToLocalTime().ToString("dd MMM yyyy · HH:mm", culture) : raw;
    }

    public static string Short(string id) => id == null ? "" : id.Length > 8 ? id.Substring(id.Length - 8) : id;
    /// <summary>A configuration id as words: <c>central_midfielder</c> as "central midfielder".</summary>
    public static string Words(string id) => (id ?? "").Replace('_', ' ');
    public static string Years(double age) => ((int)Math.Floor(age)).ToString();
}

/// <summary>The web's <c>Loaded</c>: a wait shown while a page's data comes (off the app's thread), then the page, or
/// the error with a retry.</summary>
public sealed class Loaded<T> : VisualElement
{
    readonly Func<Task<T>> load;
    readonly Func<T, VisualElement> build;
    readonly string unavailable;
    int generation;

    public Loaded(Func<Task<T>> load, Func<T, VisualElement> build, string what = "Loading…",
        string unavailable = "Couldn’t load this section. Try again shortly.")
    {
        this.load = load;
        this.build = build;
        this.unavailable = unavailable;
        style.flexGrow = 1;
        Reload(what);
    }

    public async void Reload(string what = "Loading…")
    {
        int request = ++generation;
        // (the page kept while it is read again; the wait shown only when there is nothing yet)
        if (childCount == 0) Add(Kit.Wait(what));
        try
        {
            var data = await load();
            if (request != generation) return;
            Clear();
            Add(build(data));
        }
        catch (Exception e)
        {
            if (request != generation) return;
            Clear();
            var box = new VisualElement();
            box.AddToClassList("failed");
            string message = e switch
            {
                ApiException { Status: 429 } => "Too many requests. Wait a moment and try again.",
                ApiException { Status: 403 } => "You don’t have access to this section.",
                ApiException { Status: 404 } => "This item is no longer available.",
                ApiException a when a.Status < 500 && a.Code != "http" => a.Message,
                OperationCanceledException => "The request timed out. Check your connection and try again.",
                System.Net.Http.HttpRequestException => "Couldn’t connect. Check your connection and try again.",
                InvalidOperationException => e.Message,
                _ => unavailable,
            };
            box.Add(new Label(message) { enableRichText = false });
            box.Add(Kit.Button("Retry", () => { Clear(); Reload(what); }, outline: true));
            Add(box);
        }
    }
}

/// <summary>Restore a page after its fresh data has been laid out, including late-loading rows.</summary>
internal sealed class PagePosition
{
    float offset;

    internal ScrollView Page()
    {
        var page = Kit.Page();
        page.RegisterCallback<DetachFromPanelEvent>(_ => offset = page.scrollOffset.y);
        page.RegisterCallback<AttachToPanelEvent>(_ =>
        {
            if (offset <= 0) return;
            float target = offset;
            void Restore(GeometryChangedEvent e)
            {
                if (page.contentViewport.layout.height <= 0 || page.contentContainer.layout.height <= page.contentViewport.layout.height) return;
                page.contentContainer.UnregisterCallback<GeometryChangedEvent>(Restore);
                page.schedule.Execute(() => page.scrollOffset = new Vector2(0, target));
            }
            page.contentContainer.RegisterCallback<GeometryChangedEvent>(Restore);
        });
        return page;
    }
}

/// <summary>The pages' parts: headings, buttons, fields, cards, a wait.</summary>
public static class Kit
{
    public static Label Text(string text, string cls = null)
    {
        var l = new Label(text);
        if (cls != null) l.AddToClassList(cls);
        return l;
    }

    /// <summary>A Player's position in short, in its color and the brand's font (P11 todo 2.14); its words on hover.</summary>
    public static Label Position(string roleId, string cls = null)
    {
        var (code, color) = P11.Protocol.Positions.Of(roleId);
        var l = Text(code, "position-code");
        if (cls != null) l.AddToClassList(cls);
        l.tooltip = SportsUI.Words(roleId);
        if (UnityEngine.ColorUtility.TryParseHtmlString(color, out var c)) l.style.color = c;
        return l;
    }

    public static VisualElement Title(string text) => Marked(text.ToUpperInvariant(), true);

    public static VisualElement Heading(string text, Button help = null)
    {
        var row = Marked(text, false);
        // Section headings use row-reverse so the brand mark precedes the label.
        if (help != null) row.Insert(0, help);
        return row;
    }

    static VisualElement Marked(string text, bool display)
    {
        // Keep the text a leaf so UI Toolkit can measure and wrap it at the available width.
        var row = new VisualElement();
        row.AddToClassList(display ? "display-row" : "section-row");
        var label = Text(text, display ? "display" : "heading");
        label.enableRichText = false;
        row.Add(label);
        row.Add(P11Design.Mark());
        return row;
    }

    public static Label Wait(string what = "Loading…") => Text(what, "loading-text");

    public static Button Button(string text, Action click, bool outline = false)
    {
        var b = new Button { text = text };
        if (click != null) b.clicked += click;
        b.AddToClassList("action");
        b.generateVisualContent += P11Design.DrawAction;
        b.AddToClassList(outline ? "button-outline" : "button");
        return b;
    }

    public static Button Tab(string text, Action select)
    {
        var tab = new Button(select) { text = text };
        tab.AddToClassList("tab");
        return tab;
    }

    public static Button Chip(string text, bool selected, Action select)
    {
        var chip = new Button { text = text };
        chip.clicked += () =>
        {
            // Keep the focused chip attached while its filter changes.
            if (chip.parent != null)
                foreach (var sibling in chip.parent.Children())
                    if (sibling.ClassListContains("chip")) sibling.EnableInClassList("on", sibling == chip);
            select();
        };
        chip.AddToClassList("chip");
        chip.EnableInClassList("on", selected);
        return chip;
    }

    public static Button Destructive(string text, string question, string detail, string accept, string decline, Func<Task> work) =>
        Destructive(text, question, () => detail, accept, decline, work);

    // Resolve late-arriving names when the manager opens the confirmation.
    public static Button Destructive(string text, string question, Func<string> detail, string accept, string decline, Func<Task> work)
    {
        var button = Button(text, null, outline: true);
        button.AddToClassList("destructive");
        button.clicked += async () =>
        {
            // Leave the opener enabled so Cancel can return keyboard focus to it.
            if (!button.enabledInHierarchy || !await ConfirmDialog.Ask(question, detail(), accept, decline, destructive: true)
                || button.panel == null || !button.enabledInHierarchy) return;
            var restore = BeginWorking(button, "Working…");
            try { await work(); }
            finally { restore(); }
        };
        return button;
    }

    public static Action BeginWorking(Button button, string label)
    {
        // Freeze the measured width during the request, then restore even inline flex sizing.
        var text = button.text;
        var width = button.style.width;
        var grow = button.style.flexGrow;
        var height = button.style.height;
        var fontSize = button.style.fontSize;
        bool hadFocus = button.panel?.focusController.focusedElement == button;
        if (button.layout.width > 0)
        {
            button.style.width = button.layout.width;
            button.style.flexGrow = 0;
            button.style.height = button.layout.height;
            // Keep the normal type size except when the label and stripes cannot share one line.
            float available = button.layout.width - 30;
            float textWidth = button.MeasureTextSize(label, 0, VisualElement.MeasureMode.Undefined,
                0, VisualElement.MeasureMode.Undefined).x;
            if (textWidth > available && available > 0)
                button.style.fontSize = Mathf.Max(12, Mathf.Floor(button.resolvedStyle.fontSize * available / textWidth));
        }
        button.text = label;
        button.AddToClassList("working");
        button.SetEnabled(false);
        return () =>
        {
            button.style.width = width;
            button.style.flexGrow = grow;
            button.style.height = height;
            button.style.fontSize = fontSize;
            button.text = text;
            button.RemoveFromClassList("working");
            button.SetEnabled(true);
            if (hadFocus && button.panel != null && button.panel.focusController.focusedElement == null)
                button.Focus();
        };
    }

    /// <summary>A button whose action waits on P11: it says "Working…" and takes no second click until done
    /// (kam: "when any operation takes some time ... it must become loading").</summary>
    public static Button Busy(string text, Func<Task> work, bool outline = false)
    {
        Button b = null;
        b = Button(text, async () =>
        {
            if (!b.enabledSelf) return;
            var restore = BeginWorking(b, "Working…");
            try { await work(); }
            finally { restore(); }
        }, outline);
        return b;
    }

    public static TextField Field(string label, string value = "", bool number = false)
    {
        var f = new TextField(label) { value = value ?? "" };
        f.AddToClassList("form-field");
        if (number) f.keyboardType = TouchScreenKeyboardType.NumberPad;
        return f;
    }

    // Keep pasted input intact. Removing a minus sign or decimal point changes the transaction.
    public static long? Whole(string raw, long min = 1, long max = long.MaxValue) =>
        long.TryParse(raw?.Trim(), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out long n) && n >= min && n <= max ? n : null;

    public static Label InputError()
    {
        var error = Text("", "input-error");
        error.style.display = DisplayStyle.None;
        return error;
    }

    public static void Feedback(Label label, string error)
    {
        label.text = error ?? "";
        label.style.display = string.IsNullOrEmpty(error) ? DisplayStyle.None : DisplayStyle.Flex;
    }

    /// <summary>A field and its button on one line, level at the bottom.</summary>
    public static VisualElement FieldRow(VisualElement field, VisualElement button)
    {
        var r = new VisualElement();
        r.AddToClassList("field-row");
        r.Add(field);
        r.Add(button);
        return r;
    }

    public static VisualElement Card()
    {
        var c = new VisualElement();
        c.AddToClassList("card");
        return c;
    }

    public static VisualElement Row(params VisualElement[] items)
    {
        var r = new VisualElement();
        r.AddToClassList("row");
        foreach (var i in items) r.Add(i);
        return r;
    }

    /// <summary>A page's scrolling body (the web's pages scroll within the frame).</summary>
    public static ScrollView Scroll()
    {
        var scroll = new ScrollView(ScrollViewMode.Vertical);
        if (Phone.On) scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        else scroll.verticalScroller.AddToClassList("p11-scrollbar");
        return scroll;
    }

    // A soft keyboard can shrink the viewport after the focused field has already been revealed.
    internal static void KeepInputVisible(ScrollView scroll)
    {
        scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(e =>
        {
            if (e.newRect.height >= e.oldRect.height || e.newRect.height <= 0) return;
            var focused = scroll.focusController?.focusedElement as VisualElement;
            var field = focused as TextField ?? focused?.GetFirstAncestorOfType<TextField>();
            if (field == null || !scroll.contentContainer.Contains(field)) return;
            scroll.schedule.Execute(() =>
            {
                if (scroll.focusController?.focusedElement == focused && scroll.contentContainer.Contains(field))
                    scroll.ScrollTo(field);
            });
        });
    }

    public static ScrollView Page()
    {
        var s = Scroll();
        KeepInputVisible(s);
        s.AddToClassList("page-scroll");
        return s;
    }

    /// <summary>A link button that opens something.</summary>
    public static Button Link(string text, Action click)
    {
        var l = new Button(click) { text = text };
        l.AddToClassList("link");
        return l;
    }
}

/// <summary>The web's creation dialog (kam, 2026-12-23): a pop-up dimming the app, a close button, its fields, Cancel
/// and the action; the action's button "Working…" while it waits; notifications when sent, failed, and a saga's end;
/// it closes when the action succeeds, an error stays shown in it.</summary>
public sealed class FormDialog : AppDialog
{
    readonly Label error;

    FormDialog(string title, IEnumerable<VisualElement> fields, string action, Func<Task<object>> onAction, P11Rest api,
        Action onDone, Func<bool> valid, Func<Task<bool>> review)
    {
        var box = new VisualElement();
        box.AddToClassList("dialog");
        P11Motion.Enter(box);
        var head = new VisualElement();
        head.AddToClassList("dialog-head");
        head.Add(Kit.Text(title, "dialog-title"));
        head.Add(P11Icons.Action(P11Icons.Close, "Close dialog", Dismiss, "dialog-close"));
        box.Add(head);
        var body = new ScrollView();
        body.AddToClassList("dialog-body");
        foreach (var f in fields) body.Add(f);
        error = Kit.Text("", "error");
        body.Add(error);
        box.Add(body);
        var actions = new VisualElement();
        actions.AddToClassList("dialog-actions");
        actions.Add(Kit.Button("Cancel", Dismiss, outline: true));
        var lifetime = api?.Lifetime ?? default;
        var submit = Kit.Busy(action, async () =>
        {
            if (valid != null && !valid()) return;
            error.text = "";
            if (review != null && (!await review() || Top != this)) return;
            Notices.Add($"{title}: sent");
            try
            {
                var r = await onAction();
                if (lifetime.IsCancellationRequested) return;
                if (Sagas.Of(r) is string saga) Sagas.Follow(api, title, saga, onDone);
                else
                {
                    Notices.Add($"{title}: done");
                    onDone?.Invoke();
                }
                Dismiss();
            }
            catch (Exception) when (lifetime.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                Notices.Add($"{title}: {e.Message}", error: true);
                error.text = e.Message;
            }
        });
        if (valid != null)
        {
            submit.SetEnabled(valid());
            body.RegisterCallback<ChangeEvent<string>>(_ =>
            {
                if (!submit.ClassListContains("working")) submit.SetEnabled(valid());
            });
        }
        actions.Add(submit);
        box.Add(actions);
        Add(box);
        // a click on the dimmed space closes it, as the web's
        RegisterCallback<ClickEvent>(e => { if (e.target == this) Dismiss(); });
    }

    public static void Show(string title, IEnumerable<VisualElement> fields, string action, Func<Task<object>> onAction,
        P11Rest api, Action onDone = null, Func<bool> valid = null, Func<Task<bool>> review = null)
    {
        if (Host != null) new FormDialog(title, fields, action, onAction, api, onDone, valid, review).Present();
    }
}

/// <summary>The notification cards at the top right, as the web's (kam: "notif cards shown on the top right section for
/// 3 seconds and once hovered pause the 3 secs timer ... also let have them a close button. they are stacked on the
/// right side"): newest on top, square-cornered.</summary>
public sealed class NoticeCards : VisualElement
{
    sealed class Shown
    {
        public Notice Notice;
        public VisualElement Card;
        public float Left = P11Design.NoticeSeconds;
        public bool Hovered;
    }

    readonly List<Shown> shown = new List<Shown>();
    readonly Action<string> open;

    ViewerOverlay viewer;

    internal void Place(VisualElement slot, ViewerOverlay match)
    {
        if (parent == slot && viewer == match) return;
        viewer = match;
        slot.Add(this);
        Refresh();
    }

    public NoticeCards(Action<string> open)
    {
        this.open = open;
        AddToClassList("notice-cards");
        pickingMode = PickingMode.Ignore;
        RegisterCallback<AttachToPanelEvent>(_ => { Notices.Fresh += Show; Notices.Changed += Refresh; });
        RegisterCallback<DetachFromPanelEvent>(_ => { Notices.Fresh -= Show; Notices.Changed -= Refresh; });
        schedule.Execute(Count).Every(100);
    }

    void Show(Notice n)
    {
        var s = new Shown { Notice = n };
        var card = new VisualElement();
        card.AddToClassList("notice-card");
        P11Motion.Enter(card);
        if (n.Error) card.AddToClassList("error");
        var icon = P11Icons.Of(n.Error ? P11Icons.Error : P11Icons.Bell, 20);
        icon.AddToClassList("notice-icon");
        card.Add(icon);
        var text = Kit.Text(n.Title, "notice-text");
        text.enableRichText = false;
        text.tooltip = n.Title;
        card.Add(text);
        var close = P11Icons.Action(P11Icons.Close, "Dismiss notification", () => Remove(s), "notice-close");
        card.Add(close);
        card.RegisterCallback<PointerEnterEvent>(_ => s.Hovered = true);
        card.RegisterCallback<PointerLeaveEvent>(_ => s.Hovered = false);
        if (n.Link != null) card.RegisterCallback<ClickEvent>(e =>
        {
            if (e.target == close || !shown.Contains(s)) return;
            Remove(s);
            open(n.Link);
        });
        s.Card = card;
        // One banner at a time. An informational update must never displace an error.
        int index = n.Error ? 0 : shown.TakeWhile(item => item.Notice.Error).Count();
        shown.Insert(index, s);
        Insert(index, card);
        Refresh();
    }

    void Refresh()
    {
        for (int i = shown.Count - 1; i >= 0; i--)
            if (!Notices.All.Contains(shown[i].Notice))
            {
                shown[i].Card.RemoveFromHierarchy();
                shown.RemoveAt(i);
            }
        for (int i = 0; i < shown.Count; i++)
            shown[i].Card.style.display = i == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        PositionInViewer();
    }

    void PositionInViewer()
    {
        if (viewer == null)
        {
            style.left = style.right = style.top = style.width = StyleKeyword.Null;
            style.visibility = StyleKeyword.Null;
            return;
        }
        if (shown.Count == 0) return;
        // The middle strip below the scoreboard and above transport belongs to match panels first.
        float top = Phone.On ? 56 : 130;
        float left = 8, right = viewer.layout.width - 8;
        foreach (var panel in viewer.Children())
        {
            if (panel.resolvedStyle.display == DisplayStyle.None || panel.layout.yMax <= top ||
                panel.layout.yMin >= top + 56) continue;
            if (panel.layout.center.x < viewer.layout.width / 2) left = Mathf.Max(left, panel.layout.xMax + 6);
            else right = Mathf.Min(right, panel.layout.xMin - 6);
        }
        style.visibility = right - left >= 260 && viewer.layout.height >= top + 120
            ? Visibility.Visible : Visibility.Hidden;
        style.top = top;
        style.width = Mathf.Clamp(right - left, 260, 360);
        style.left = Mathf.Max(left, right - 360);
        style.right = StyleKeyword.Auto;
    }

    void Count()
    {
        if (shown.Count == 0) return;
        if (viewer != null) PositionInViewer();
        foreach (var s in shown.Where(s => !s.Hovered).ToList())
        {
            s.Left -= .1f;
            if (s.Left <= 0) Remove(s);
        }
    }

    void Remove(Shown s)
    {
        shown.Remove(s);
        s.Card.RemoveFromHierarchy();
        Refresh();
    }
}

/// <summary>The text caret in every text box white and blinking (kam: "the cursor inside the textbox ... must be white
/// and blinking, for every text box"): UI Toolkit draws it but never blinks it, so the focused box's caret is shown and
/// hidden every half second here.</summary>
public static class Caret
{
    const string Hidden = "p11-caret-hidden";
    static IVisualElementScheduledItem blinking;
    static TextElement current;

    /// <summary>Every text box under a root blinks its caret while focused.</summary>
    public static void Watch(VisualElement root)
    {
        root.RegisterCallback<FocusInEvent>(e => Start(e.target as VisualElement), TrickleDown.TrickleDown);
        root.RegisterCallback<FocusOutEvent>(_ => Stop(), TrickleDown.TrickleDown);
    }

    static void Start(VisualElement focused)
    {
        Stop();
        var text = focused as TextElement ?? focused?.Q<TextElement>();
        if (text == null || !text.selection.isSelectable) return;
        current = text;
        text.RemoveFromClassList(Hidden);
        bool on = true;
        blinking = text.schedule.Execute(() =>
        {
            on = !on;
            text.EnableInClassList(Hidden, !on);
        }).Every(530);
    }

    static void Stop()
    {
        blinking?.Pause();
        blinking = null;
        current?.RemoveFromClassList(Hidden);
        current = null;
    }
}
