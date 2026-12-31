using System;
using System.Linq;
using System.Threading.Tasks;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>A page that reads its data again when something it shows was changed from the top bar.</summary>
public interface IReloads
{
    void Reload();
}

/// <summary>The signed-in shell. Page changes replace the content, leaving the navigation mounted.</summary>
public sealed class AppFrame : VisualElement
{
    // the phone's order everywhere (kam; P11 todo 2.24)
    public static readonly (string path, string icon, string label)[] Destinations =
    {
        ("watch", P11Icons.Watch, "Watch"),
        ("clubs", P11Icons.Clubs, "Clubs"),
        ("leagues", P11Icons.Leagues, "Leagues and Cups"),
        ("market", P11Icons.Market, "Market"),
        ("invitations", P11Icons.Invitations, "Invitations"),
        ("wallet", P11Icons.Wallet, "Wallet"),
        ("account", P11Icons.Account, "Account")
    };
    public static int IndexOf(string path) => Array.FindIndex(Destinations, item => item.path == path);

    static readonly int[] Primary = { 0, 1, 2, 3 };
    static readonly int[] Secondary = { 4, 5, 6 };

    readonly Action<int> navigate;
    readonly Action<string> open;
    readonly VisualElement content = new VisualElement();
    readonly ScrollView rail = new ScrollView();
    readonly VisualElement dock = new VisualElement();
    internal readonly VisualElement NoticeSlot = new VisualElement();
    readonly P11Rest api;
    readonly Button bell, balance;
    readonly Label count, balanceText;
    long? total;
    int balanceRead;
    Notice newest;
    bool narrow;
    readonly Button more;
    // on a phone the friendlies float over the page's corner (kam; P11 todo 2.27)
    readonly VisualElement floatShade = new VisualElement(), floatPlay = new VisualElement();
    readonly Button floatButton;
    readonly VisualElement railMarker = Marker(), dockMarker = Marker();
    readonly Button[] items = new Button[Destinations.Length];
    readonly Button[] shortcuts = new Button[Primary.Length];
    ShellSheet currentSheet;
    // A close and the next submit can be dispatched in the same panel update.
    ShellSheet ActiveSheet => currentSheet?.parent == null ? null : currentSheet;
    bool compact, measured;
    int selected;
    public string Section => Destinations[selected].label;

    public AppFrame(string username, Action<int> navigate, Action<string> open, P11Rest api = null)
    {
        this.api = api;
        this.navigate = navigate;
        this.open = open;
        AddToClassList("frame");
        var header = new VisualElement();
        header.AddToClassList("topbar");
        foreach (var name in new[] { "mark", "wordmark" })
        {
            var image = new VisualElement { pickingMode = PickingMode.Ignore };
            image.AddToClassList(name);
            image.style.backgroundImage = Resources.Load<Texture2D>("P11/" + name);
            header.Add(image);
        }
        NoticeSlot.AddToClassList("notice-slot");
        header.Add(NoticeSlot);
        // a friendly started from any page, and the Tokens (kam, 2026-12-31; P11 todo 2.13)
        var play = new VisualElement();
        play.AddToClassList("top-play");
        play.Add(PlayAction("Play Friendly", "top-friendly", FriendlyDialogs.Invite, outline: false));
        play.Add(PlayAction("Play Bot", "top-bot", FriendlyDialogs.PlayBot, outline: true));
        header.Add(play);
        balance = new Button(ShowTokens) { name = "top-tokens", tooltip = "Tokens" };
        balance.AddToClassList("top-tokens");
        balance.Add(P11Icons.Of("coin", 20));
        balanceText = Kit.Text("", "top-tokens-number");
        balanceText.pickingMode = PickingMode.Ignore;
        balance.Add(balanceText);
        header.Add(balance);
        bell = P11Icons.Action(P11Icons.Bell, "Notifications", ShowNotifications, "bell");
        count = Kit.Text("", "bell-unread");
        count.pickingMode = PickingMode.Ignore;
        bell.Add(count);
        header.Add(bell);
        var user = Kit.Text(username ?? "", "user");
        user.tooltip = user.text;
        user.enableRichText = false;
        header.Add(user);
        Add(header);

        var body = new VisualElement();
        body.AddToClassList("body");
        rail.AddToClassList("rail");
        rail.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        for (int i = 0; i < items.Length; i++)
        {
            var button = items[i] = Item(i, false);
            button.RegisterCallback<FocusInEvent>(_ => rail.ScrollTo(button));
            rail.Add(button);
        }
        body.Add(rail);
        content.AddToClassList("content");
        body.Add(content);
        floatShade.AddToClassList("float-shade");
        floatShade.RegisterCallback<ClickEvent>(_ => OpenPlay(false));
        body.Add(floatShade);
        floatPlay.AddToClassList("float-play");
        floatPlay.Add(PlayAction("Friendly", "float-friendly", FriendlyDialogs.Invite, outline: true));
        floatPlay.Add(PlayAction("Bot", "float-bot", FriendlyDialogs.PlayBot, outline: true));
        floatButton = Kit.Button("Play", () => OpenPlay(!floatPlay.ClassListContains("open")));
        floatButton.name = "float-play";
        floatPlay.Add(floatButton);
        floatPlay.RegisterCallback<NavigationCancelEvent>(e =>
        {
            if (!floatPlay.ClassListContains("open")) return;
            e.StopPropagation();
            AppDialog.ClosedFrame = Time.frameCount;
            OpenPlay(false);
            floatButton.Focus();
        });
        body.Add(floatPlay);
        Add(body);
        dock.AddToClassList("dock");
        for (int i = 0; i < Primary.Length; i++)
            dock.Add(shortcuts[i] = Item(Primary[i], true));
        more = Item(-1, true);
        dock.Add(more);
        Add(dock);

        RegisterCallback<GeometryChangedEvent>(e => Resize(e.newRect.size));
        RegisterCallback<AttachToPanelEvent>(_ => { Notices.Changed += RefreshBell; FriendlyWatcher.WaitingChanged += ShowWaiting; RefreshBell(); ShowWaiting(); ReadBalance(); });
        RegisterCallback<DetachFromPanelEvent>(_ => { Notices.Changed -= RefreshBell; FriendlyWatcher.WaitingChanged -= ShowWaiting; CloseSheet(); });
    }

    /// <summary>A friendly's button: its dialog over the User's own Teams, read as it is pressed; the page behind reads
    /// its data again once it is made.</summary>
    Button PlayAction(string label, string name, Action<P11Rest, System.Collections.Generic.List<OwnTeam>, Action> dialog, bool outline)
    {
        Button button = null;
        button = Kit.Button(label, async () =>
        {
            OpenPlay(false);
            if (api == null || !button.enabledSelf) return;
            button.SetEnabled(false);
            try
            {
                var own = FriendlyDialogs.OwnTeams(await api.MyClubs());
                if (panel == null || AppDialog.Host == null || AppDialog.Host.childCount > 0) return;
                if (own.Count > 0) dialog(api, own, () => content.Query().ToList().OfType<IReloads>().FirstOrDefault()?.Reload());
                else
                {
                    Notices.Add("Create a Club first: a friendly needs a Team");
                    navigate(IndexOf("clubs"));
                }
            }
            catch (Exception e) { Notices.Add($"{label}: {e.Message}", error: true); }
            finally { button.SetEnabled(true); }
        }, outline);
        button.name = name;
        return button;
    }

    /// <summary>The floating Play's choices put away; false when they were not shown.</summary>
    public bool ClosePlay()
    {
        if (!floatPlay.ClassListContains("open")) return false;
        OpenPlay(false);
        return true;
    }

    /// <summary>The floating Play's two choices shown or put away.</summary>
    void OpenPlay(bool open)
    {
        floatPlay.EnableInClassList("open", open);
        floatShade.EnableInClassList("open", open);
        floatButton.text = open ? "Close" : "Play";
    }

    /// <summary>How many invitations wait, on Invitations in the left menu and on the dock's More (P11 todo 2.25).</summary>
    void ShowWaiting()
    {
        foreach (var label in this.Query<Label>(className: "nav-count").ToList()) WriteWaiting(label);
    }

    static Label WaitingCount()
    {
        var label = Kit.Text("", "nav-count");
        label.pickingMode = PickingMode.Ignore;
        WriteWaiting(label);
        return label;
    }

    static void WriteWaiting(Label label)
    {
        int n = FriendlyWatcher.Waiting;
        label.text = n > 99 ? "99+" : n.ToString();
        label.style.display = n == 0 ? DisplayStyle.None : DisplayStyle.Flex;
    }

    /// <summary>The Tokens the User has, the Wallet's and every Club's, read again.</summary>
    async void ReadBalance()
    {
        if (api == null) return;
        int read = ++balanceRead;
        try
        {
            var w = await api.Wallet();
            if (read == balanceRead) ShowTotal(w);
        }
        catch (Exception) { /* the last one read stays; the next page reads it again */ }
    }

    static long Total(WalletOut w) => (w?.Wallet?.Total ?? 0) + (w?.Clubs?.Sum(c => c?.Total ?? 0) ?? 0);

    void ShowTotal(WalletOut w)
    {
        total = Total(w);
        WriteTotal();
    }

    void WriteTotal()
    {
        if (total is not long n) return;
        balanceText.text = narrow ? Fmt.Brief(n) : n.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);
        balance.tooltip = Fmt.Tokens(n);
    }

    /// <summary>The Tokens in detail: the User's, each Club's and all together, and the way to the Wallet.</summary>
    internal async void ShowTokens()
    {
        if (ActiveSheet != null || AppDialog.Host == null || api == null) return;
        var menu = Sheet("Tokens", "coin");
        menu.List.Add(Kit.Wait("Loading the balances…"));
        menu.Foot("Go to Wallet", () => { menu.Close(); navigate(IndexOf("wallet")); });
        menu.Open(compact ? null : balance);
        int read = ++balanceRead;
        try
        {
            var wallet = api.Wallet();
            var clubs = api.MyClubs();
            await Task.WhenAll(wallet, clubs);
            var w = wallet.Result;
            if (read == balanceRead) ShowTotal(w);
            if (menu.parent == null) return;
            var names = (clubs.Result ?? new System.Collections.Generic.List<ClubOut>()).ToDictionary(c => c.Id, c => c.Name);
            menu.List.Clear();
            menu.List.Add(TokenRow("User's balance", w?.Wallet));
            foreach (var b in w?.Clubs ?? new System.Collections.Generic.List<BalanceOut>())
                menu.List.Add(TokenRow(names.TryGetValue(b.ClubId ?? "", out var n) ? n : $"Club {Fmt.Short(b.ClubId)}", b));
            var all = new VisualElement();
            all.AddToClassList("token-row");
            all.AddToClassList("token-all");
            all.Add(Kit.Text("Total", "token-name"));
            all.Add(Kit.Text(Fmt.Tokens(Total(w)), "token-number"));
            menu.List.Add(all);
        }
        catch (Exception e)
        {
            menu.List.Clear();
            menu.List.Add(Kit.Text(e.Message, "bell-empty"));
        }
    }

    static VisualElement TokenRow(string name, BalanceOut b)
    {
        var row = new VisualElement();
        row.AddToClassList("token-row");
        var words = new VisualElement();
        words.AddToClassList("token-words");
        var title = Kit.Text(name, "token-name");
        title.enableRichText = false;
        words.Add(title);
        words.Add(Kit.Text($"earned {b?.Earned ?? 0:N0}, bought {b?.Bought ?? 0:N0}", "bell-time"));
        row.Add(words);
        row.Add(Kit.Text(Fmt.Tokens(b?.Total ?? 0), "token-number"));
        return row;
    }

    Button Item(int index, bool bottom)
    {
        string label = index < 0 ? "More" : Destinations[index].label;
        var item = new Button(() =>
        {
            if (index < 0) ShowMore();
            else navigate(index);
        }) { name = (bottom ? "dock-" : "rail-") + (index < 0 ? "more" : Destinations[index].path), tooltip = label };
        item.AddToClassList("nav-item");
        var icon = P11Icons.Of(index < 0 ? "more" : Destinations[index].icon, bottom ? 25 : 26);
        if (index < 0 || Destinations[index].path == "invitations") icon.Add(WaitingCount());
        item.Add(icon);
        var text = Kit.Text(bottom && index == IndexOf("leagues") ? "Leagues" : label, "nav-label");
        text.pickingMode = PickingMode.Ignore;
        item.Add(text);
        item.Add(Decoration("nav-focus"));
        return item;
    }

    static VisualElement Decoration(string role)
    {
        var element = new VisualElement { pickingMode = PickingMode.Ignore };
        element.AddToClassList(role);
        return element;
    }

    static VisualElement Marker()
    {
        var edge = Decoration("nav-marker");
        edge.Add(Decoration("nav-notch"));
        return edge;
    }

    // One marker per navigation surface. Its parent always owns the selected icon and label.
    static void Select(Button button, VisualElement marker)
    {
        if (marker.parent == button) return;
        marker.parent?.RemoveFromClassList("on");
        button.AddToClassList("on");
        button.Add(marker);
    }

    Button CurrentShortcut()
    {
        int at = Array.IndexOf(Primary, selected);
        return at < 0 ? more : shortcuts[at];
    }

    public void SetPage(int tab, VisualElement page)
    {
        CloseSheet();
        OpenPlay(false);
        selected = tab;
        Select(items[selected], railMarker);
        Select(CurrentShortcut(), dockMarker);
        content.Clear();
        content.Add(page);
        if (panel != null) ReadBalance();
        if (!compact) RevealSelection();
    }

    void RevealSelection()
    {
        rail.schedule.Execute(() => { if (!compact && rail.contentViewport.layout.height > 0) rail.ScrollTo(items[selected]); });
    }

    void Resize(Vector2 size)
    {
        if (size.x <= 0 || size.y <= 0) return;
        bool bottom = size.x <= 1040;
        // A notification may open before the first layout pass. Only close it on a real breakpoint crossing.
        bool changed = measured && compact != bottom;
        measured = true;
        var focused = panel.focusController.focusedElement as VisualElement;
        bool restore = changed && (ActiveSheet?.More == true ||
            (focused != null && (rail.Contains(focused) || dock.Contains(focused))));
        if (changed)
        {
            CloseSheet();
            OpenPlay(false);
        }
        compact = bottom;
        EnableInClassList("with-dock", compact);
        // The same five shortcuts fit along the short edge with room for a full touch target each.
        bool sideDock = bottom && size.x >= 560 && size.y >= 5 * P11Design.Target && size.y <= 560 && size.x > size.y;
        EnableInClassList("side-dock", sideDock);
        EnableInClassList("narrow", size.x - (sideDock ? 72 : 0) <= 650);
        EnableInClassList("small", size.x <= 365);
        // the top bar's buttons and Tokens before the name and the wordmark
        bool tight = size.x - (sideDock ? 72 : 0) <= 820;
        EnableInClassList("tight-top", tight);
        if (narrow != tight)
        {
            narrow = tight;
            WriteTotal();
        }
        EnableInClassList("low-frame", size.y <= 840);
        EnableInClassList("shallow", size.y <= 560);
        EnableInClassList("slim-rail", size.x <= 1220);
        if (!compact)
        {
            bool low = size.y <= 649, shortRail = size.y <= 540;
            float pad = low ? 6 : 18;
            float height = low ? Mathf.Clamp((size.y - 64 - 2 * pad) / items.Length, 54, 74)
                : Mathf.Clamp(size.y * .106f, 74, 96);
            rail.contentContainer.style.paddingTop = rail.contentContainer.style.paddingBottom = pad;
            rail.EnableInClassList("short-rail", shortRail);
            foreach (var button in items)
            {
                button.style.height = height;
                var icon = button.Q(className: "icon");
                icon.style.width = icon.style.height = shortRail ? 21 : low ? 23 : 26;
                icon.style.marginBottom = shortRail ? 2 : low ? 4 : 8;
            }
            RevealSelection();
        }
        if (restore) schedule.Execute(() =>
        {
            (compact ? CurrentShortcut() : items[selected]).Focus();
        });
    }

    public void CloseSheet() => ActiveSheet?.Close();

    ShellSheet Sheet(string title, string icon = null, bool notifications = false)
    {
        var menu = new ShellSheet(title, icon, notifications);
        currentSheet = menu;
        menu.RegisterCallback<DetachFromPanelEvent>(_ => { if (currentSheet == menu) currentSheet = null; });
        return menu;
    }

    void ShowMore()
    {
        if (ActiveSheet != null || !compact || AppDialog.Host == null) return;
        var menu = Sheet("More");
        foreach (int i in Secondary)
        {
            var d = Destinations[i];
            var row = new Button(() => { menu.Close(); navigate(i); }) { name = "more-" + d.path, tooltip = d.label };
            row.AddToClassList("more-option");
            row.EnableInClassList("on", i == selected);
            row.Add(P11Icons.Of(d.icon));
            row.Add(Kit.Text(d.label, "option-label"));
            if (d.path == "invitations") row.Add(WaitingCount());
            row.Add(P11Icons.Of("next", 16));
            menu.List.Add(row);
        }
        menu.Open(null);
    }

    void RefreshBell()
    {
        int n = Notices.Unread;
        count.text = n.ToString();
        count.style.display = n == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        bell.tooltip = n == 0 ? "Notifications" : $"Notifications, {n} unread";
        if (ActiveSheet != null && ActiveSheet.Notifications) ActiveSheet.UpdateNotices(open);
        // something happened: it may have cost or brought Tokens
        var latest = Notices.All.FirstOrDefault();
        if (latest == newest) return;
        newest = latest;
        if (latest != null) ReadBalance();
    }

    void ShowNotifications()
    {
        if (ActiveSheet != null || AppDialog.Host == null) return;
        var menu = Sheet("Notifications", P11Icons.Bell, notifications: true);
        menu.UpdateNotices(open);
        menu.Open(compact ? null : bell);
        menu.schedule.Execute(Notices.ReadAll).StartingIn(1000);
    }
}

/// <summary>One focus scope for the dock's More sheet, the notification list and the Tokens.</summary>
sealed class ShellSheet : AppDialog
{
    public readonly ScrollView List = new ScrollView();
    public readonly bool Notifications, More;
    readonly VisualElement box = new VisualElement();
    readonly Button close;
    readonly Button clear;
    Button anchor;

    public ShellSheet(string title, string icon, bool notifications)
    {
        Notifications = notifications;
        More = icon == null;
        AddToClassList("shell-sheet");
        box.AddToClassList("sheet-box");
        var head = new VisualElement();
        head.AddToClassList("sheet-head");
        if (icon != null) head.Add(P11Icons.Of(icon));
        head.Add(Kit.Text(title, "dialog-title"));
        close = P11Icons.Action(P11Icons.Close, "Close " + title, Close);
        head.Add(close);
        box.Add(head);
        List.AddToClassList("sheet-list");
        List.verticalScroller.AddToClassList("p11-scrollbar");
        box.Add(List);
        if (Notifications)
        {
            clear = Kit.Button("Clear all", Notices.Clear, outline: true);
            box.Add(clear);
        }
        Add(box);
        RegisterCallback<ClickEvent>(e => { if (e.target == this) Close(); });
        RegisterCallback<NavigationCancelEvent>(e => { e.StopPropagation(); Close(); });
        RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) { e.StopPropagation(); Close(); } });
        RegisterCallback<GeometryChangedEvent>(_ => Place());
    }

    /// <summary>The button under the list.</summary>
    public void Foot(string label, Action click) => box.Add(Kit.Button(label, click));

    public void Open(Button desktopAnchor)
    {
        anchor = desktopAnchor;
        EnableInClassList("anchored", anchor != null);
        P11Motion.Enter(box);
        Present(anchor == null ? null : close);
    }

    void Place()
    {
        EnableInClassList("short-sheet", contentRect.height < 300);
        if (anchor == null) return;
        var point = this.WorldToLocal(anchor.worldBound.max);
        float width = Mathf.Min(420, layout.width - 16);
        box.style.width = width;
        box.style.left = P11.Protocol.MenuPlace.Left(point.x, width, layout.width);
        box.style.top = point.y + 16;
        box.style.maxHeight = Mathf.Max(0, layout.height - point.y - 24);
    }

    public void Close()
    {
        if (parent != null) Dismiss();
    }

    public void UpdateNotices(Action<string> open)
    {
        var notices = Notices.All.Take(30).ToArray();
        // Keep focused links mounted when the one-second read timer clears the badge.
        if (notices.Length > 0 && List.childCount == notices.Length &&
            notices.Select((n, i) => List[i].userData == n).All(same => same))
        {
            for (int i = 0; i < notices.Length; i++) List[i].EnableInClassList("unread", !notices[i].Read);
            return;
        }
        bool refocus = focusController?.focusedElement is VisualElement el && (List.Contains(el) || el == clear);
        List.Clear();
        clear.style.display = notices.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        if (notices.Length == 0) List.Add(Kit.Text("No notifications yet.", "bell-empty"));
        foreach (var n in notices)
        {
            VisualElement row = n.Link == null ? new VisualElement() : new Button(() => { Close(); open(n.Link); });
            row.userData = n;
            row.AddToClassList("bell-item");
            row.EnableInClassList("unread", !n.Read);
            row.EnableInClassList("notice-error", n.Error);
            string icon = n.Error ? P11Icons.Error : n.Link == null ? "check" :
                n.Link.StartsWith("/matches/") ? P11Icons.Watch : P11Icons.Invitations;
            row.Add(P11Icons.Of(icon, 20));
            var text = new VisualElement();
            text.AddToClassList("notice-detail");
            var title = Kit.Text(n.Title, "bell-text");
            title.enableRichText = false;
            text.Add(title);
            text.Add(Kit.Text(When(n.At), "bell-time"));
            row.Add(text);
            if (n.Link != null) row.Add(P11Icons.Of("next", 16));
            List.Add(row);
        }
        if (refocus) close.Focus();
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
