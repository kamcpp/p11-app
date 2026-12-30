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
    public static string Tokens(long n) => n.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture) + " Tokens";
    public static string Pct(double x) => $"{Math.Round(x * 100)}%";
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
/// app's run (the web keeps them for the browser's session), newest first, the last 100; each new one a card.</summary>
public static class Notices
{
    public const int Kept = 100;
    public static readonly List<Notice> All = new List<Notice>();
    public static event Action<Notice> Fresh;
    public static event Action Changed;
    static int made;

    public static int Unread => All.Count(n => !n.Read);

    public static void Add(string title, string link = null, bool error = false)
    {
        var n = new Notice { Id = $"{DateTime.UtcNow.Ticks}-{made++}", Title = title, Link = link, Error = error, At = DateTime.Now };
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        Debug.Log($"[p11] notice{(error ? " (error)" : "")}: {title}");
#endif
        All.Insert(0, n);
        if (All.Count > Kept) All.RemoveRange(Kept, All.Count - Kept);
        Fresh?.Invoke(n);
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

    public Loaded(Func<Task<T>> load, Func<T, VisualElement> build, string what = "Loading…")
    {
        this.load = load;
        this.build = build;
        style.flexGrow = 1;
        Reload(what);
    }

    public async void Reload(string what = "Loading…")
    {
        // (the page kept while it is read again; the wait shown only when there is nothing yet)
        if (childCount == 0) Add(Kit.Wait(what));
        try
        {
            var data = await load();
            Clear();
            Add(build(data));
        }
        catch (Exception e)
        {
            Clear();
            var box = new VisualElement();
            box.AddToClassList("failed");
            box.Add(new Label(e is ApiException a ? a.Message : e.Message));
            box.Add(Kit.Button("Retry", () => { Clear(); Reload(what); }, outline: true));
            Add(box);
        }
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

    public static Label Heading(string text) => Text(text, "heading");

    public static Label Wait(string what = "Loading…") => Text(what, "loading-text");

    public static Button Button(string text, Action click, bool outline = false)
    {
        var b = new Button(click) { text = text };
        b.AddToClassList(outline ? "button-outline" : "button");
        return b;
    }

    /// <summary>A button whose action waits on P11: it says "Working…" and takes no second click until done
    /// (kam: "when any operation takes some time ... it must become loading").</summary>
    public static Button Busy(string text, Func<Task> work, bool outline = false)
    {
        Button b = null;
        b = Button(text, async () =>
        {
            if (!b.enabledSelf) return;
            b.SetEnabled(false);
            b.text = "Working…";
            try { await work(); }
            finally
            {
                b.text = text;
                b.SetEnabled(true);
            }
        }, outline);
        return b;
    }

    public static TextField Field(string label, string value = "", bool number = false)
    {
        var f = new TextField(label) { value = value ?? "" };
        f.AddToClassList("form-field");
        if (number) f.keyboardType = TouchScreenKeyboardType.NumberPad;
        if (number) f.RegisterValueChangedCallback(e =>
        {
            var digits = new string((e.newValue ?? "").Where(char.IsDigit).ToArray());
            if (digits != e.newValue) f.SetValueWithoutNotify(digits);
        });
        return f;
    }

    public static long Number(TextField f) => long.TryParse(f.value?.Trim(), out var n) ? n : 0;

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
    public static ScrollView Page()
    {
        var s = new ScrollView(ScrollViewMode.Vertical);
        s.AddToClassList("page-scroll");
        return s;
    }

    /// <summary>A link-like label that opens something.</summary>
    public static Label Link(string text, Action click)
    {
        var l = Text(text, "link");
        l.RegisterCallback<ClickEvent>(_ => click());
        return l;
    }
}

/// <summary>The web's creation dialog (kam, 2026-12-23): a pop-up dimming the app, a close button, its fields, Cancel
/// and the action; the action's button "Working…" while it waits; notifications when sent, failed, and a saga's end;
/// it closes when the action succeeds, an error stays shown in it.</summary>
public sealed class FormDialog : VisualElement
{
    public static VisualElement Host;

    readonly Label error;

    FormDialog(string title, IEnumerable<VisualElement> fields, string action, Func<Task<object>> onAction, P11Rest api, Action onDone)
    {
        AddToClassList("dialog-dim");
        Phone.Pad(this);
        var box = new VisualElement();
        box.AddToClassList("dialog");
        var head = new VisualElement();
        head.AddToClassList("dialog-head");
        head.Add(Kit.Text(title, "dialog-title"));
        var close = P11Icons.Of(P11Icons.Close, 20);
        close.AddToClassList("dialog-close");
        close.RegisterCallback<ClickEvent>(_ => RemoveFromHierarchy());
        head.Add(close);
        box.Add(head);
        var body = new ScrollView();
        body.AddToClassList("dialog-body");
        foreach (var f in fields) body.Add(f);
        error = Kit.Text("", "error");
        body.Add(error);
        box.Add(body);
        var actions = new VisualElement();
        actions.AddToClassList("dialog-actions");
        actions.Add(Kit.Button("Cancel", RemoveFromHierarchy, outline: true));
        actions.Add(Kit.Busy(action, async () =>
        {
            error.text = "";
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
                RemoveFromHierarchy();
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
        }));
        box.Add(actions);
        Add(box);
        // a click on the dimmed space closes it, as the web's
        RegisterCallback<ClickEvent>(e => { if (e.target == this) RemoveFromHierarchy(); });
    }

    public static void Show(string title, IEnumerable<VisualElement> fields, string action, Func<Task<object>> onAction, P11Rest api, Action onDone = null) =>
        Host?.Add(new FormDialog(title, fields, action, onAction, api, onDone));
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
        public float Left = 3f;
        public bool Hovered;
    }

    readonly List<Shown> shown = new List<Shown>();
    readonly Action<string> open;

    public NoticeCards(Action<string> open)
    {
        this.open = open;
        AddToClassList("notice-cards");
        pickingMode = PickingMode.Ignore;
        Notices.Fresh += n => Show(n);
        schedule.Execute(Count).Every(100);
    }

    void Show(Notice n)
    {
        var s = new Shown { Notice = n };
        var card = new VisualElement();
        card.AddToClassList("notice-card");
        if (n.Error) card.AddToClassList("error");
        var icon = P11Icons.Of(n.Error ? P11Icons.Error : P11Icons.Bell, 20);
        icon.AddToClassList("notice-icon");
        card.Add(icon);
        card.Add(Kit.Text(n.Title, "notice-text"));
        var close = P11Icons.Of(P11Icons.Close, 18);
        close.AddToClassList("notice-close");
        close.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); Remove(s); });
        card.Add(close);
        card.RegisterCallback<PointerEnterEvent>(_ => s.Hovered = true);
        card.RegisterCallback<PointerLeaveEvent>(_ => s.Hovered = false);
        if (n.Link != null) card.RegisterCallback<ClickEvent>(_ => { Remove(s); open(n.Link); });
        s.Card = card;
        shown.Insert(0, s);
        Insert(0, card);
    }

    void Count()
    {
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
    }
}

/// <summary>The bell in the top bar, as the web's (kam: "Impl the notifs section (bell sign)"): the unread count on it;
/// open, the notifications newest first, each leading where it says, all marked read; cleared at will.</summary>
public sealed class Bell : VisualElement
{
    readonly Label count;
    readonly VisualElement menu;
    readonly Action<string> open;

    public Bell(Action<string> open)
    {
        this.open = open;
        AddToClassList("bell");
        var icon = P11Icons.Of(P11Icons.Bell, 24);
        Add(icon);
        count = Kit.Text("", "bell-unread");
        Add(count);
        menu = new VisualElement();
        menu.AddToClassList("bell-menu");
        menu.style.display = DisplayStyle.None;
        // (in the app's top layer, over every page, not under the bar's later siblings: kam, "the notif section is
        // openend behind all other ocmponents, it must be on top")
        RegisterCallback<AttachToPanelEvent>(_ => (FormDialog.Host ?? this).Add(menu));
        RegisterCallback<DetachFromPanelEvent>(_ => menu.RemoveFromHierarchy());
        icon.RegisterCallback<ClickEvent>(_ => Toggle());
        Notices.Changed += Refresh;
        RegisterCallback<DetachFromPanelEvent>(_ => Notices.Changed -= Refresh);
        Refresh();
    }

    /// <summary>The list closed, on a click outside the bell and its list (as the settings menu).</summary>
    public void Close() => menu.style.display = DisplayStyle.None;

    /// <summary>Whether a picked element is the bell or its list.</summary>
    public bool Holds(VisualElement e)
    {
        for (; e != null; e = e.parent) if (e == this || e == menu) return true;
        return false;
    }

    void Toggle()
    {
        bool opening = menu.style.display == DisplayStyle.None;
        if (opening && menu.parent != null)
        {
            // under the bell, its right edge at the bell's, never past the window's (P11 todo 1.5.78)
            var at = menu.parent.WorldToLocal(new Vector2(worldBound.xMax, worldBound.yMax));
            menu.style.top = at.y + 8;
            menu.style.left = P11.Protocol.MenuPlace.Left(at.x, Phone.On ? 361 : 380, menu.parent.layout.width);
        }
        menu.style.display = opening ? DisplayStyle.Flex : DisplayStyle.None;
        if (opening)
        {
            Fill();
            schedule.Execute(Notices.ReadAll).StartingIn(1000);
        }
    }

    void Refresh()
    {
        int n = Notices.Unread;
        count.text = n.ToString();
        count.style.display = n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        if (menu.style.display == DisplayStyle.Flex) Fill();
    }

    void Fill()
    {
        menu.Clear();
        if (Notices.All.Count == 0)
        {
            menu.Add(Kit.Text("No notifications yet.", "bell-empty"));
            return;
        }
        foreach (var n in Notices.All.Take(30))
        {
            var row = new VisualElement();
            row.AddToClassList("bell-item");
            if (!n.Read) row.AddToClassList("unread");
            if (n.Error) row.AddToClassList("error");
            row.Add(Kit.Text($"{n.Title}  ·  {When(n.At)}", "bell-text"));
            if (n.Link != null) row.RegisterCallback<ClickEvent>(_ => { menu.style.display = DisplayStyle.None; open(n.Link); });
            menu.Add(row);
        }
        menu.Add(Kit.Button("Clear all", Notices.Clear, outline: true));
    }

    static string When(DateTime at)
    {
        var ago = DateTime.Now - at;
        if (ago.TotalMinutes < 1) return "just now";
        if (ago.TotalHours < 1) return $"{(int)ago.TotalMinutes} min ago";
        if (ago.TotalDays < 1) return $"{(int)ago.TotalHours} h ago";
        return at.ToString("yyyy-MM-dd");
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

    public Payment(P11Rest api, IEnumerable<(string, long)> items, string clubId = null)
    {
        this.api = api;
        Items = items.ToList();
        ClubId = clubId;
    }

    /// <summary>The price: the invoice's total.</summary>
    public long Price => Invoice.Total(Items);

    public long Shortfall
    {
        get
        {
            var has = ClubId == null ? Wallet?.Total : Club?.Total;
            return has is long h ? Math.Max(0, Price - h) : 0;
        }
    }

    /// <summary>What the Club's balance pays and what the Wallet pays (all of it when no Club pays).</summary>
    public (long club, long wallet) Split => Invoice.Split(Price, ClubId != null, Club?.Total ?? 0);

    /// <summary>Whether the Club and the Wallet together hold the price.</summary>
    public bool Affordable => Invoice.Affordable(Split.wallet, Wallet?.Total ?? 0);

    public async Task Load()
    {
        var w = await api.Wallet();
        Wallet = w?.Wallet;
        Club = ClubId == null ? null : w?.Clubs?.FirstOrDefault(c => c.ClubId == ClubId);
    }

    /// <summary>Tokens from the Wallet into the Club: earned ones first, then bought. Returns how many moved.</summary>
    public async Task<long> Move(long amount)
    {
        if (ClubId == null || Wallet == null || amount <= 0) return 0;
        long earned = Math.Min(amount, Wallet.Earned ?? 0);
        long bought = Math.Min(amount - earned, Wallet.Bought ?? 0);
        await api.Transfer(new TransferIn { ClubId = ClubId, To = "club", Earned = earned > 0 ? earned : null, Bought = bought > 0 ? bought : null });
        await Load();
        return earned + bought;
    }

    /// <summary>Before paying: what the Club lacks moved from the Wallet (always, P11 todo 1.5.65).</summary>
    public async Task Settle()
    {
        await Load();
        if (ClubId != null && Shortfall > 0) await Move(Shortfall);
    }
}

/// <summary>The invoice, as the web's: each item and its Tokens, the total, large, bold and lavender as on the Wallet page
/// (P11 todo 1.5.65); then the Club's balance and the User's balance, green and smaller (P11 todo 1.5.66).</summary>
public sealed class PaymentInvoice : VisualElement
{
    readonly Payment p;
    readonly VisualElement split;

    public PaymentInvoice(Payment payment)
    {
        p = payment;
        AddToClassList("payment");
        foreach (var (words, tokens) in p.Items) Add(Row(words, tokens, "payment-number"));
        var line = new VisualElement();
        line.AddToClassList("payment-rule");
        Add(line);
        Add(Row("Total", p.Price, "payment-total", "payment-total-words"));
        split = new VisualElement();
        split.Add(Kit.Text("Reading the balances…", "muted"));
        Add(split);
        Start();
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

    async void Start()
    {
        try
        {
            await p.Load();
            split.Clear();
            // the balances, their numbers green and smaller (P11 todo 1.5.66, kam: "just show Club's balance and User's balance
            // and the numbers in Green font and in smaller fonts")
            if (p.ClubId != null) split.Add(Row("Club's balance", p.Club?.Total ?? 0, "payment-balance", "muted"));
            split.Add(Row("User's balance", p.Wallet?.Total ?? 0, "payment-balance", "muted"));
            if (!p.Affordable) split.Add(Kit.Text("Not enough Tokens: buy Tokens in the Wallet.", "error"));
        }
        catch (Exception e)
        {
            split.Clear();
            split.Add(Kit.Text(e is ApiException a ? a.Message : e.Message, "error"));
        }
    }
}

/// <summary>A yes-or-no question over the app (P11 todo 1.5.65: a payment's Pay and Cancel each confirmed).</summary>
public sealed class ConfirmDialog : VisualElement
{
    ConfirmDialog(string question, string detail, Action<bool> answer)
    {
        AddToClassList("dialog-dim");
        Phone.Pad(this);
        var box = new VisualElement();
        box.AddToClassList("dialog");
        box.AddToClassList("dialog-small");
        box.Add(Kit.Text(question, "dialog-title"));
        box.Add(Kit.Text(detail, "muted"));
        var actions = new VisualElement();
        actions.AddToClassList("dialog-actions");
        actions.Add(Kit.Button("No", () => { RemoveFromHierarchy(); answer(false); }, outline: true));
        actions.Add(Kit.Button("Yes", () => { RemoveFromHierarchy(); answer(true); }));
        box.Add(actions);
        Add(box);
    }

    /// <summary>The User's answer: yes or no.</summary>
    public static Task<bool> Ask(string question, string detail)
    {
        var answered = new TaskCompletionSource<bool>();
        if (FormDialog.Host == null) answered.SetResult(false);
        else FormDialog.Host.Add(new ConfirmDialog(question, detail, a => answered.TrySetResult(a)));
        return answered.Task;
    }
}

/// <summary>The payment dialog, the same for every Token payment, as the web's (P11 todo 1.5.65, kam: "1) the payment has
/// a title "Play a Bot now" 2) a table like an inovice ... 3) ... Pay Cancel buttons, clicking outside wont close the
/// dialog. 4) both Cancel and Pay must ask for confirmation. 5) This must become the theme for anywhere we have token
/// payment"): titled by what is bought, its own fields first, the invoice, Pay and Cancel each confirmed; no close icon,
/// a click outside does nothing.</summary>
public sealed class PaymentDialog : VisualElement
{
    readonly VisualElement invoice;
    readonly Label error;
    Payment payment;

    PaymentDialog(string title, IEnumerable<VisualElement> fields, Payment first, Func<Task<object>> onPay, P11Rest api, Action onDone)
    {
        AddToClassList("dialog-dim");
        Phone.Pad(this);
        var box = new VisualElement();
        box.AddToClassList("dialog");
        var head = new VisualElement();
        head.AddToClassList("dialog-head");
        head.Add(Kit.Text(title, "dialog-title"));
        box.Add(head);
        var body = new ScrollView();
        body.AddToClassList("dialog-body");
        foreach (var f in fields ?? Enumerable.Empty<VisualElement>()) body.Add(f);
        invoice = new VisualElement();
        body.Add(invoice);
        error = Kit.Text("", "error");
        body.Add(error);
        box.Add(body);
        var actions = new VisualElement();
        actions.AddToClassList("dialog-actions");
        actions.Add(Kit.Button("Cancel", async () =>
        {
            if (await ConfirmDialog.Ask("Cancel this payment?", "Nothing is paid.")) RemoveFromHierarchy();
        }, outline: true));
        actions.Add(Kit.Busy("Pay", async () =>
        {
            if (!await ConfirmDialog.Ask($"Pay {Fmt.Tokens(payment.Price)}?", title)) return;
            error.text = "";
            Notices.Add($"{title}: sent");
            try
            {
                await payment.Settle();
                var r = await onPay();
                if (Sagas.Of(r) is string saga) Sagas.Follow(api, title, saga, onDone);
                else
                {
                    Notices.Add($"{title}: done");
                    onDone?.Invoke();
                }
                RemoveFromHierarchy();
            }
            catch (Exception e)
            {
                var why = e is ApiException a ? a.Message : e.Message;
                Notices.Add($"{title}: {why}", error: true);
                error.text = why;
            }
        }));
        box.Add(actions);
        Add(box);
        Use(first);
        // (no close on a click outside: P11 todo 1.5.65)
    }

    /// <summary>The payment shown and paid: another when what is bought changes (a Cup entry's Team and its Club).</summary>
    public void Use(Payment p)
    {
        payment = p;
        invoice.Clear();
        invoice.Add(new PaymentInvoice(p));
    }

    public static PaymentDialog Show(string title, IEnumerable<VisualElement> fields, Payment payment, Func<Task<object>> onPay, P11Rest api, Action onDone = null)
    {
        var dialog = new PaymentDialog(title, fields, payment, onPay, api, onDone);
        FormDialog.Host?.Add(dialog);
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
