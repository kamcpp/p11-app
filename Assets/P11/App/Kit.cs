// The pages' shared parts (step 1.6.5b1), as the web app's (webapp/lib/src/ui.dart, notices.dart, payment.dart):
// every outcome a notification, a saga followed to its end, a wait always shown (kam: "whatever that pends on the
// back must show proper loading"), the creation dialog, the notification cards and the bell, the payment section.
// Nothing here waits on the app's thread: the calls are the protocol layer's, off it.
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

/// <summary>A notification: what happened, when, and where it leads.</summary>
public sealed class Notice
{
    public string Id, Title, Link;
    public DateTime At;
    public bool Error, Read;
}

/// <summary>The signed-in User's notifications, as the web's (kam: "all events must be shown as notif"): kept for the
/// app's run (the web keeps them for the browser's session), newest first, the last 100. Routine advisories stay in the bell.</summary>
public static class Notices
{
    public const int Kept = 100;
    public static readonly List<Notice> All = new List<Notice>();
    public static event Action<Notice> Fresh;
    public static event Action Changed;
    static int made;

    public static int Unread => All.Count(n => !n.Read);

    public static void Add(string title, string link = null, bool error = false, bool announce = true)
    {
        var n = new Notice { Id = $"{DateTime.UtcNow.Ticks}-{made++}", Title = title, Link = link, Error = error, At = DateTime.Now };
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        Debug.Log($"[p11] notice{(error ? " (error)" : "")}: {title}");
#endif
        All.Insert(0, n);
        if (All.Count > Kept) All.RemoveRange(Kept, All.Count - Kept);
        if (announce) Fresh?.Invoke(n);
        Changed?.Invoke();
    }

    public static void ReadAll()
    {
        foreach (var n in All) n.Read = true;
        Changed?.Invoke();
    }

    public static void Clear()
    {
        All.Clear();
        Changed?.Invoke();
    }

    /// <summary>Another account signed in: its own (none yet).</summary>
    public static void Use() => Clear();
}

/// <summary>A saga followed to its end (kam: "the sagas initiated by the backend, must be tracked by the ui/ux and
/// proper messages must be shown"): under way, then done or failed, as notifications.</summary>
public static class Sagas
{
    public static async void Follow(P11Rest api, string title, string sagaId, Action onDone = null)
    {
        Notices.Add($"{title}: under way");
        for (int n = 0; n < 120; n++)
        {
            await Task.Delay(1500);
            try
            {
                var st = await api.SagaState(sagaId);
                if (st?.State == "done")
                {
                    Notices.Add($"{title}: done");
                    onDone?.Invoke();
                    return;
                }
                if (st?.State == "failed")
                {
                    Notices.Add($"{title} failed: {st.Reason ?? "it was undone"}", error: true);
                    return;
                }
            }
            catch (Exception) { /* asked again */ }
        }
        Notices.Add($"{title}: still under way; look again later");
    }

    /// <summary>A flow's saga, when its answer says one is under way (202).</summary>
    public static string Of(object answer) =>
        answer is RestAnswer a && a.Status == 202 ? Flow.FromJson(a.Body)?.SagaId : null;
}

/// <summary>The web's <c>act</c>: a call whose every outcome is a notification, its saga followed.</summary>
public static class Act
{
    public static async Task<T> Run<T>(P11Rest api, Func<Task<T>> call, string done = null, Action onDone = null)
    {
        try
        {
            var r = await call();
            if (Sagas.Of(r) is string saga) Sagas.Follow(api, done ?? "Your request", saga, onDone);
            else
            {
                if (done != null) Notices.Add(done);
                onDone?.Invoke();
            }
            return r;
        }
        catch (ApiException e) { Notices.Add(e.Message, error: true); }
        catch (Exception e) { Notices.Add(e.Message, error: true); }
        return default;
    }

    public static Task Run(P11Rest api, Func<Task> call, string done = null, Action onDone = null) =>
        Run<object>(api, async () => { await call(); return null; }, done, onDone);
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

    public static VisualElement Heading(string text) => Marked(text, false);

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
        var submit = Kit.Busy(action, async () =>
        {
            if (valid != null && !valid()) return;
            error.text = "";
            if (review != null && (!await review() || Top != this)) return;
            Notices.Add($"{title}: sent");
            try
            {
                var r = await onAction();
                if (Sagas.Of(r) is string saga) Sagas.Follow(api, title, saga, onDone);
                else
                {
                    Notices.Add($"{title}: done");
                    onDone?.Invoke();
                }
                Dismiss();
            }
            catch (ApiException e)
            {
                Notices.Add($"{title}: {e.Message}", error: true);
                error.text = e.Message;
            }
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

/// <summary>How a payment is met, as the web's (kam: "when doing anything that has a payment ... a section in the
/// creation dialog"): what is bought, its price, the balance paying it (a Club's, else the Wallet), and before paying what
/// that balance lacks moved from the Wallet, always (P11 todo 1.5.65, kam: "no chekcbox, if the club has no money, we
/// always take it from user's wallet. do not change the sagaor flow, we only provide true for that option").</summary>
public sealed class Payment
{
    readonly P11Rest api;
    /// <summary>What is bought: each line's words and its Tokens (the invoice's rows).</summary>
    public readonly List<(string words, long tokens)> Items;
    public readonly string ClubId;
    public BalanceOut Club, Wallet;
    public long Transferred { get; private set; }
    public bool TransferPending { get; private set; }

    public Payment(P11Rest api, IEnumerable<(string, long)> items, string clubId = null)
    {
        this.api = api;
        Items = items.ToList();
        ClubId = clubId;
    }

    // A missing, non-integer or out-of-range price must never become a free purchase.
    public static long? PriceOf(PricesOut prices, string item)
    {
        if (string.IsNullOrWhiteSpace(item)) return null;
        return Invoice.ReadPrice((prices?.Prices as JObject)?[item]);
    }

    public static Payment Priced(P11Rest api, string words, long? price, string clubId) =>
        price is long amount && amount >= 0 ? new Payment(api, new[] { (words, amount) }, clubId) : null;

    /// <summary>The price: the invoice's total.</summary>
    public long Price => Invoice.Total(Items);

    public bool HasBalances => Wallet?.Total >= 0 && (ClubId == null || Club?.Total >= 0);

    /// <summary>What the Club pays and what the Wallet pays (all of it when no Club pays).</summary>
    public (long club, long wallet) Split => Invoice.Split(Price, ClubId != null, Club?.Total ?? 0);

    // Check both the total and the transferable portions before moving any Tokens.
    public bool Affordable => Price == 0 || (HasBalances && Invoice.Affordable(Split.wallet, Wallet.Total.Value)
        && (ClubId == null || Split.wallet == 0 || CanTransfer(Split.wallet)));

    bool CanTransfer(long amount) =>
        (Wallet.Earned ?? 0) >= 0 && (Wallet.Bought ?? 0) >= Math.Max(0, amount - (Wallet.Earned ?? 0));

    (long earned, long bought) Funding()
    {
        if (ClubId == null || !HasBalances) return (0, 0);
        long amount = Split.wallet;
        long earned = Math.Min(amount, Wallet.Earned ?? 0);
        return (earned, amount - earned);
    }

    internal string FundingNote()
    {
        if (ClubId == null || !HasBalances || Split.wallet == 0) return "";
        var (earned, bought) = Funding();
        return $"Move {Fmt.Tokens(Split.wallet)} from your Wallet to the club now ({earned:N0} earned, {bought:N0} bought).";
    }

    // A transfer funds the club immediately. A bid is only charged on seller acceptance.
    internal VisualElement Review(bool offer)
    {
        var box = SportsUI.Group("payment-review");
        void Line(string label, long amount)
        {
            box.Add(SportsUI.Group("review-line", Kit.Text(label, "review-label"),
                Kit.Text(Fmt.Tokens(amount), "review-value")));
        }
        if (offer)
        {
            Line("Move from Wallet now", Split.wallet);
            Line("Club pays if accepted", Price);
        }
        else Line(ClubId == null ? "Wallet pays now" : "Club pays now", Price);
        if (!HasBalances) return box;
        if (ClubId != null)
        {
            long funded = Club.Total.Value + Split.wallet;
            if (offer) Line("Club after transfer", funded);
            Line(offer ? "Club if accepted" : "Club after payment", funded - Price);
        }
        Line("Wallet after", Wallet.Total.Value - Split.wallet);
        return box;
    }

    public async Task Load()
    {
        Wallet = Club = null;
        var w = await api.Wallet();
        Wallet = w?.Wallet;
        Club = ClubId == null ? null : w?.Clubs?.FirstOrDefault(c => c?.ClubId == ClubId);
    }

    /// <summary>Check again after confirmation. Only transfer the full shortfall, earned first.</summary>
    public async Task<bool> Settle()
    {
        if (Price == 0) return true;
        var approved = Funding();
        var balances = (Wallet?.Total, Club?.Total);
        await Load();
        if (!Affordable) return false;
        if (approved != Funding())
            throw new InvalidOperationException("Balances changed. Review the new Wallet transfer before confirming again.");
        if (balances != (Wallet?.Total, Club?.Total))
            throw new InvalidOperationException("Balances changed. Review the updated amounts before confirming again.");
        long amount = Split.wallet;
        if (ClubId == null || amount == 0) return true;
        long earned = Math.Min(amount, Wallet.Earned ?? 0);
        long bought = amount - earned;
        TransferPending = true;
        await api.Transfer(new TransferIn { ClubId = ClubId, To = "club", Earned = earned > 0 ? earned : null, Bought = bought > 0 ? bought : null });
        Transferred += amount;
        TransferPending = false;
        await Load();
        if (!HasBalances || Club.Total < Price)
            throw new InvalidOperationException("Couldn’t verify the transfer. Check the Wallet.");
        return true;
    }
}

/// <summary>The invoice, as the web's: each item and its Tokens, the total, large, bold and lavender as on the Wallet page
/// (P11 todo 1.5.65); then the Club's balance and the User's balance, green and smaller (P11 todo 1.5.66).</summary>
public sealed class PaymentInvoice : VisualElement
{
    readonly Payment p;
    readonly VisualElement split;

    public VisualElement Total { get; }

    public PaymentInvoice(Payment payment, bool offer = false)
    {
        p = payment;
        AddToClassList("payment");
        foreach (var (words, tokens) in p.Items) Add(Row(words, tokens, "payment-number"));
        var line = new VisualElement();
        line.AddToClassList("payment-rule");
        Add(line);
        Total = Row(offer ? "Offer" : "Total", p.Price, "payment-total", "payment-total-words");
        Total.AddToClassList("invoice-total");
        split = new VisualElement();
        split.Add(Kit.Text("Reading the balances…", "muted"));
        Add(split);
    }

    static VisualElement Row(string words, long tokens, string numberClass, string wordsClass = null)
    {
        var row = new VisualElement();
        row.AddToClassList("payment-row");
        var w = Kit.Text(words, wordsClass ?? "payment-words");
        w.style.flexGrow = 1;
        row.Add(w);
        row.Add(Kit.Text(Fmt.Tokens(tokens), numberClass));
        return row;
    }

    internal void RenderBalances()
    {
        split.Clear();
        if (!p.HasBalances) return;
        if (p.ClubId != null) split.Add(Row("Club's balance", p.Club.Total.Value, "payment-balance", "muted"));
        split.Add(Row("Wallet balance", p.Wallet.Total.Value, "payment-balance", "muted"));
        if (p.Affordable && p.FundingNote() is string note && note.Length > 0)
            split.Add(Kit.Text(note, "funding-note"));
    }
}

/// <summary>A yes-or-no question over the app (P11 todo 1.5.65: a payment's Pay and Cancel each confirmed).</summary>
public sealed class ConfirmDialog : AppDialog
{
    readonly Action back;
    public override void Back() => back();

    ConfirmDialog(string question, string detail, Action<bool> answer, string accept, string decline, bool destructive, VisualElement summary)
    {
        AddToClassList("confirmation");
        EnableInClassList("destructive-confirmation", destructive);
        var box = new VisualElement();
        box.AddToClassList("dialog");
        P11Motion.Enter(box);
        box.AddToClassList("dialog-small");
        var title = Kit.Text(question, "dialog-title");
        var description = Kit.Text(detail, "muted");
        title.enableRichText = description.enableRichText = false;
        title.style.whiteSpace = WhiteSpace.Normal;
        var body = Kit.Scroll();
        body.AddToClassList("confirmation-body");
        body.Add(title);
        body.Add(description);
        if (summary != null) body.Add(summary);
        box.Add(body);
        var actions = new VisualElement();
        actions.AddToClassList("dialog-actions");
        bool answered = false;
        void Complete(bool accepted)
        {
            if (answered) return;
            answered = true;
            Dismiss();
            answer(accepted);
        }
        // Session expiry removes the entire dialog stack, including pending questions.
        RegisterCallback<DetachFromPanelEvent>(_ =>
        {
            if (answered) return;
            answered = true;
            answer(false);
        });
        back = () => Complete(false);
        actions.Add(Kit.Button(decline, back, outline: true));
        var yes = Kit.Button(accept, () => Complete(true), outline: destructive);
        yes.name = "confirm-accept";
        if (destructive) yes.AddToClassList("destructive");
        actions.Add(yes);
        box.Add(actions);
        Add(box);
    }

    /// <summary>The User's answer: yes or no.</summary>
    public static Task<bool> Ask(string question, string detail, string accept = "Yes", string decline = "No", bool destructive = false, VisualElement summary = null)
    {
        // A duplicate invocation must never share a positive answer with the original operation.
        if (Host == null || Top is ConfirmDialog) return Task.FromResult(false);
        var answered = new TaskCompletionSource<bool>();
        var dialog = new ConfirmDialog(question, detail, a => answered.TrySetResult(a), accept, decline, destructive, summary);
        dialog.Present(dialog.Q<Button>(className: "button-outline"));
        return answered.Task;
    }
}

/// <summary>Local validation points to the control that needs attention.</summary>
internal sealed class FieldError : Exception
{
    public readonly VisualElement Field;

    public FieldError(VisualElement field, string message) : base(message) => Field = field;
}

/// <summary>The payment dialog, the same for every Token payment, as the web's (P11 todo 1.5.65, kam: "1) the payment has
/// a title "Play a Bot now" 2) a table like an inovice ... 3) ... Pay Cancel buttons, clicking outside wont close the
/// dialog. 4) both Cancel and Pay must ask for confirmation. 5) This must become the theme for anywhere we have token
/// payment"): titled by what is bought, its own fields first, the invoice, its button and Cancel each confirmed; no close
/// icon, a click outside does nothing. Its button is named by what it does, the title's first word ("Create", "Sign"),
/// never "Pay" (P11 todo 2.12).</summary>
public sealed class PaymentDialog : AppDialog
{
    readonly VisualElement invoice;
    readonly VisualElement total = new VisualElement();
    readonly Label error;
    readonly Label validation = Kit.Text("", "error");
    readonly Label warning = Kit.Text("", "error");
    PaymentInvoice current;
    readonly Button pay;
    readonly Func<Task<object>> defaultAction;
    Payment payment;
    Func<Task<object>> submit;
    bool submitting;
    Payment funded;
    Action<string> trackPending;
    internal long QuotedPrice => payment.Price;
    internal Func<string> ReviewContext { get; set; }
    internal Func<Task<Payment>> Requote { get; set; }
    readonly Func<string> offerClub;

    string CancelDetail()
    {
        if (funded == null) return "No Tokens are spent.";
        if (funded != payment || funded.TransferPending || !funded.HasBalances || funded.Club.Total < funded.Transferred)
            return "Check your Wallet and Club balances.";
        // Distinguish the transferred amount from a pre-existing Club balance.
        if (funded.Club.Total > funded.Transferred)
            return funded.Transferred == 1 ? "1 Token was transferred to your Club." :
                $"{Fmt.Tokens(funded.Transferred)} were transferred to your Club.";
        return funded.Transferred == 1 ? "1 Token remains in your Club." :
            $"{Fmt.Tokens(funded.Transferred)} remain in your Club.";
    }

    /// <summary>Asked first, as every payment's Cancel.</summary>
    public override async void Back()
    {
        if (submitting) return;
        if (offerClub != null && funded == null) { Dismiss(); return; }
        if (await ConfirmDialog.Ask("Cancel this payment?", CancelDetail(), "Cancel payment", "Go back")) Dismiss();
    }

    PaymentDialog(string title, IEnumerable<VisualElement> fields, Payment first, Func<Task<object>> onPay, P11Rest api,
        Action onDone, Action prepare = null, Func<string> offerClub = null)
    {
        this.offerClub = offerClub;
        var box = new VisualElement();
        box.AddToClassList("dialog");
        P11Motion.Enter(box);
        var head = new VisualElement();
        head.AddToClassList("dialog-head");
        head.Add(Kit.Text(title, "dialog-title"));
        box.Add(head);
        var body = new ScrollView();
        body.AddToClassList("dialog-body");
        body.verticalScroller.AddToClassList("p11-scrollbar");
        box.AddToClassList("payment-dialog");
        // Use the area inside the safe insets, independent of how much the invoice contains.
        RegisterCallback<GeometryChangedEvent>(_ =>
        {
            float height = contentRect.height;
            box.EnableInClassList("compact-payment", height <= (Phone.On ? 600 : 760));
            box.EnableInClassList("short-payment", height <= 520);
        });
        // Disable the group as a unit so locked fields stay locked after a failed payment.
        // Leave the scroll view and invoice readable while the request is in flight.
        var inputs = new VisualElement();
        inputs.AddToClassList("payment-inputs");
        foreach (var field in fields ?? Enumerable.Empty<VisualElement>())
        {
            inputs.Add(field);
            if (!field.ClassListContains("form-field")) continue;
            var label = field.Children().OfType<Label>().FirstOrDefault();
            if (label == null) continue;
            label.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                // Leave a gap between a short label and the control in the 76-point column.
                float width = label.MeasureTextSize(label.text, 0, VisualElement.MeasureMode.Undefined,
                    0, VisualElement.MeasureMode.Undefined).x;
                field.EnableInClassList("inline-label", width > 0 && width <= 70);
            });
        }
        validation.AddToClassList("field-error");
        inputs.RegisterCallback<ChangeEvent<string>>(_ => ClearValidation());
        inputs.RegisterCallback<ChangeEvent<bool>>(_ => ClearValidation());
        body.Add(inputs);
        invoice = new VisualElement();
        body.Add(invoice);
        error = Kit.Text("", "error");
        error.style.display = DisplayStyle.None;
        body.Add(error);
        box.Add(body);
        box.Add(total);
        warning.AddToClassList("payment-warning");
        box.Add(warning);
        var actions = new VisualElement();
        actions.AddToClassList("dialog-actions");
        string deed = title.Split(' ')[0];
        pay = Kit.Button(offerClub == null ? deed : "Review offer", null);
        pay.name = "payment-submit";
        var cancel = Kit.Button("Cancel", Back, outline: true);
        actions.Add(cancel);

        bool Ready()
        {
            ClearValidation();
            error.style.display = DisplayStyle.None;
            try
            {
                prepare?.Invoke();
                return true;
            }
            catch (FieldError e)
            {
                validation.text = e.Message;
                inputs.Insert(inputs.IndexOf(e.Field) + 1, validation);
                validation.schedule.Execute(() =>
                {
                    body.ScrollTo(e.Field);
                    body.ScrollTo(validation);
                });
                return false;
            }
        }

        pay.clicked += async () =>
        {
            if (Top != this || !pay.enabledSelf || submitting || !Ready()) return;
            var confirmed = payment;
            var action = submit;
            bool offer = offerClub != null;
            string question = offer ? $"Offer {Fmt.Tokens(confirmed.Price)}?" : $"{title} for {Fmt.Tokens(confirmed.Price)}?";
            string context = ReviewContext?.Invoke();
            string detail = offer ? $"{title} · {confirmed.Items[0].words}\n{offerClub()} pays the seller if they accept." :
                context ?? (confirmed.ClubId == null ? "Paid from your Wallet." : "Paid by your club.");
            string transfer = confirmed.FundingNote();
            if (transfer.Length > 0) detail += "\n" + transfer;
            if (offer && confirmed.Split.wallet > 0) detail += "\nIf declined, the transfer stays in the club.";
            if (!await ConfirmDialog.Ask(question, detail, offer ? "Send offer" : deed, "Go back",
                summary: confirmed.Review(offer))) return;
            // A new selection, even at the same price, needs its own confirmation.
            // A scheduled kick-off can expire while the confirmation is open.
            if (Top != this || confirmed != payment || action != submit || submitting || !Ready() || context != ReviewContext?.Invoke()) return;
            submitting = true;
            var restore = Kit.BeginWorking(pay, "Working…");
            cancel.SetEnabled(false);
            inputs.SetEnabled(false);
            try
            {
                if (Requote != null)
                {
                    var fresh = await Requote() ?? throw new InvalidOperationException("Couldn’t verify the latest price. Try again shortly.");
                    if (Top != this) return;
                    if (fresh.ClubId != confirmed.ClubId || !fresh.Items.SequenceEqual(confirmed.Items))
                    {
                        Replace(fresh, action);
                        error.text = "The price changed. Review the new total and confirm again.";
                        error.style.display = DisplayStyle.Flex;
                        error.schedule.Execute(() => body.ScrollTo(error));
                        return;
                    }
                }
                if (!await confirmed.Settle() || Top != this) return;
                if (!offer) Notices.Add($"{title}: sent");
                var r = await action();
                if (Sagas.Of(r) is string saga)
                {
                    if (trackPending != null) trackPending(saga);
                    else Sagas.Follow(api, title, saga, onDone);
                }
                else
                {
                    if (!offer) Notices.Add($"{title}: done");
                    onDone?.Invoke();
                }
                Dismiss();
            }
            catch (Exception e)
            {
                // A transfer can succeed even when the subsequent request fails.
                // Keep the original error and do not unlock retry with stale balances.
                if (confirmed.TransferPending || confirmed.Transferred > 0) funded = confirmed;
                await ReadBalances(confirmed);
                var why = e.Message;
                Notices.Add($"{title}: {why}", error: true);
                error.text = why;
                error.style.display = DisplayStyle.Flex;
                error.schedule.Execute(() => body.ScrollTo(error));
            }
            finally
            {
                submitting = false;
                inputs.SetEnabled(true);
                cancel.SetEnabled(true);
                restore();
                if (parent != null && current != null) RenderPayment();
            }
        };
        actions.Add(pay);
        box.Add(actions);
        Add(box);
        defaultAction = onPay;
        Use(first);
        // (no close on a click outside: P11 todo 1.5.65)
    }

    internal void ClearValidation() => validation.RemoveFromHierarchy();

    // A changed team or item invalidates the displayed amount and any outstanding price read.
    internal async void Quote(Func<Task<Payment>> read)
    {
        if (submitting) return;
        Requote = read;
        Use(null);
        invoice.Clear();
        invoice.Add(Kit.Text("Checking price…", "muted"));
        Payment price;
        try { price = await read(); }
        catch (Exception) { price = null; }
        if (parent == null || Requote != read) return;
        if (price != null) Use(price);
        else
        {
            invoice.Clear();
            invoice.Add(Kit.Text("Couldn’t verify the price.", "error"));
            invoice.Add(Kit.Button("Retry price", () => Quote(read), outline: true));
        }
    }

    /// <summary>A pending price clears the old invoice. Cancel remains available until settlement.</summary>
    public void Use(Payment p, Func<Task<object>> onPay = null)
    {
        if (submitting) return;
        Replace(p, onPay);
    }

    void Replace(Payment p, Func<Task<object>> onPay = null)
    {
        ClearValidation();
        payment = p;
        submit = p == null ? null : onPay ?? defaultAction;
        pay.EnableInClassList("price-unavailable", true);
        pay.SetEnabled(false);
        warning.style.display = DisplayStyle.None;
        error.style.display = DisplayStyle.None;
        invoice.Clear();
        total.Clear();
        current = p == null ? null : new PaymentInvoice(p, offerClub != null);
        if (current != null)
        {
            invoice.Add(current);
            total.Add(current.Total);
            _ = LoadInvoice(current, p);
        }
        // A Cup supplies its own loading/error status until it binds an action.
        else if (defaultAction != null)
            invoice.Add(Kit.Text("Price unavailable. Refresh to try again.", "error"));
    }

    static async Task ReadBalances(Payment p)
    {
        try { await p.Load(); }
        catch (Exception) { /* Load clears the previous balances before requesting new ones. */ }
    }

    async Task LoadInvoice(PaymentInvoice view, Payment p)
    {
        await ReadBalances(p);
        // An older Club's response must never unlock the current invoice.
        if (view == current) RenderPayment();
    }

    void RenderPayment()
    {
        current.RenderBalances();
        bool affordable = payment.Affordable;
        if (!affordable)
        {
            long missing = payment.HasBalances ? payment.Split.wallet - payment.Wallet.Total.Value : 0;
            warning.text = missing > 0
                ? $"You need {missing:#,0} more {(missing == 1 ? "Token" : "Tokens")}."
                : "Balances unavailable. Reopen to retry.";
        }
        else warning.text = "";
        warning.style.display = affordable ? DisplayStyle.None : DisplayStyle.Flex;
        pay.EnableInClassList("price-unavailable", !affordable);
        pay.SetEnabled(affordable && submit != null);
    }

    /// <summary>Validate before asking, then freeze the request before settlement starts.</summary>
    public static PaymentDialog ShowForm<T>(string title, IEnumerable<VisualElement> fields, Payment payment,
        Func<T> read, Func<T, Task<object>> send, P11Rest api, Action onDone, Func<string> offerClub = null,
        Action<string> trackPending = null)
    {
        T request = default;
        var dialog = new PaymentDialog(title, fields, payment, () => send(request), api, onDone, () => request = read(), offerClub);
        dialog.trackPending = trackPending;
        if (Host != null) dialog.Present();
        return dialog;
    }

    public static PaymentDialog Show(string title, IEnumerable<VisualElement> fields, Payment payment, Func<Task<object>> onPay, P11Rest api, Action onDone = null)
    {
        var dialog = new PaymentDialog(title, fields, payment, onPay, api, onDone);
        if (Host != null) dialog.Present();
        return dialog;
    }
}

/// <summary>The text caret in every text box white and blinking (kam: "the cursor inside the textbox ... must be white
/// and blinking, for every text box"): UI Toolkit draws it but never blinks it, so the focused box's caret is shown and
/// hidden every half second here.</summary>
public static class Caret
{
    static readonly Color White = new Color32(0xF5, 0xF7, 0xFC, 0xFF);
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
        text.selection.cursorColor = White;
        bool on = true;
        blinking = text.schedule.Execute(() =>
        {
            on = !on;
            text.selection.cursorColor = on ? White : Color.clear;
        }).Every(530);
    }

    static void Stop()
    {
        blinking?.Pause();
        blinking = null;
        if (current != null) current.selection.cursorColor = White;
        current = null;
    }
}
