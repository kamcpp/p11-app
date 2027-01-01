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
        ("invitations", P11Icons.Invitations, "Friendlies"),
        ("clubs", P11Icons.Clubs, "Home"),
        ("wallet", P11Icons.Wallet, "Wallet"),
        ("leagues", P11Icons.Leagues, "Competitions"),
        ("market", P11Icons.Market, "Market"),
        ("account", P11Icons.Account, "Account"),
        ("squad", P11Icons.Groups, "Squad"),
        ("matches", "calendar", "Matches")
    };
    public static int IndexOf(string path) => Array.FindIndex(Destinations, item => item.path == path);

    static readonly int[] Primary = { 2, 7, 8, 4, 5 };

    readonly Action<int> navigate;
    readonly Action<string> open;
    readonly VisualElement content = new VisualElement();
    readonly ScrollView rail = new ScrollView();
    readonly VisualElement dock = new VisualElement();
    internal readonly VisualElement NoticeSlot = new VisualElement();
    readonly P11Rest api;
    readonly Label balanceText;
    readonly Button balance;
    long? total;
    int balanceRead;
    Notice newest;
    bool narrow;
    readonly Button bell;
    readonly Label count;
    readonly Button club, account, wallet;
    readonly Label clubName;
    readonly Label[] invitationBadges, offerBadges;
    Button watchOpener;
    internal VisualElement Current => content.childCount == 0 ? null : content[content.childCount - 1];
    internal int Selected => selected;
    string clubId;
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
        Button Tool(string path, string icon, string title)
        {
            var button = new Button(() =>
            {
                if (path == "wallet" && Current is WalletPage) return;
                open("/" + path);
            }) { name = "header-" + path, tooltip = title };
            button.AddToClassList("manager-tool");
            if (icon != null) button.Add(P11Icons.Of(icon, 20));
            header.Add(button);
            return button;
        }
        club = new Button(() => open("/clubs/" + clubId)) { name = "header-club" };
        club.AddToClassList("manager-tool");
        club.AddToClassList("club-tool");
        clubName = Kit.Text("", "manager-name");
        clubName.enableRichText = false;
        club.Add(clubName);
        club.Add(Kit.Text("Club details", "manager-caption"));
        header.Add(club);
        SetClub(null, null);
        NoticeSlot.AddToClassList("notice-slot");
        header.Add(new VisualElement { style = { flexGrow = 1 } });
        wallet = Tool("wallet", P11Icons.Wallet, "Wallet");
        wallet.Add(Kit.Text("Wallet", "wallet-label"));
        balance = new Button(ShowTokens) { name = "top-tokens", tooltip = "Wallet and club balances" };
        balance.AddToClassList("top-tokens");
        balance.Add(P11Icons.Of("coin", 20));
        balanceText = Kit.Text("Tokens", "top-tokens-number");
        balanceText.pickingMode = PickingMode.Ignore;
        balance.Add(balanceText);
        header.Add(balance);
        bell = P11Icons.Action(P11Icons.Bell, "Notifications", ShowNotifications, "bell");
        count = Kit.Text("", "bell-unread");
        count.pickingMode = PickingMode.Ignore;
        bell.Add(count);
        header.Add(bell);
        account = Tool("account", null, "Account");
        var user = Kit.Text(string.IsNullOrEmpty(username) ? "Account" : username, "manager-name");
        user.enableRichText = false;
        account.Add(P11Icons.Of(P11Icons.Account, 22));
        account.Add(user);
        Add(header);
        Add(NoticeSlot);

        var body = new VisualElement();
        body.AddToClassList("body");
        rail.AddToClassList("rail");
        rail.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        // Keep route indices stable for existing links while putting Home first in focus order.
        foreach (int i in Primary)
        {
            var button = items[i] = Item(i, false);
            button.RegisterCallback<FocusInEvent>(_ => rail.ScrollTo(button));
            rail.Add(button);
        }
        body.Add(rail);
        content.AddToClassList("content");
        body.Add(content);
        // on a phone Play floats over the page's corner instead of standing in Matches' heading (kam; P11 todo 2.27)
        var floating = MatchPlay();
        floating.name = "float-play";
        body.Add(floating);
        Add(body);
        dock.AddToClassList("dock");
        for (int i = 0; i < Primary.Length; i++)
            dock.Add(shortcuts[i] = Item(Primary[i], true));
        Label[] Badges(int tab)
        {
            var badges = new[] { Kit.Text("", "match-count"), Kit.Text("", "match-count") };
            items[tab].Add(badges[0]);
            shortcuts[Array.IndexOf(Primary, tab)].Add(badges[1]);
            return badges;
        }
        invitationBadges = Badges(IndexOf("matches"));
        offerBadges = Badges(IndexOf("market"));
        SetOffer(false);
        SetInvitations(0);
        Add(dock);

        RegisterCallback<GeometryChangedEvent>(e => Resize(e.newRect.size));
        RegisterCallback<AttachToPanelEvent>(_ => { Notices.Changed += RefreshBell; FriendlyWatcher.WaitingChanged += ShowWaiting; RefreshBell(); ShowWaiting(); });
        RegisterCallback<DetachFromPanelEvent>(_ => { Notices.Changed -= RefreshBell; FriendlyWatcher.WaitingChanged -= ShowWaiting; CloseSheet(); });
    }

    internal static Button MatchPlay()
    {
        var play = Kit.Button("Play", null);
        play.name = "match-play";
        play.clicked += () => play.GetFirstAncestorOfType<AppFrame>()?.OpenPlay(play);
        return play;
    }

    void OpenPlay(Button play)
    {
        if (ActiveSheet != null || AppDialog.Host == null || api == null) return;
        var origin = Current;
        var menu = Sheet("Play");
        menu.AddToClassList("play-sheet");
        void Choice(string label, string name, Action<P11Rest, System.Collections.Generic.List<OwnTeam>, Action> dialog)
        {
            var choice = Kit.Busy(label, async () =>
            {
                menu.List.SetEnabled(false);
                try
                {
                    var own = FriendlyDialogs.OwnTeams(await api.ManagerClubs());
                    if (panel == null || Current != origin || AppDialog.Top != menu) return;
                    menu.Close();
                    if (own.Count == 0)
                    {
                        Notices.Add("Finish club setup on Home to play a friendly.");
                        navigate(IndexOf("clubs"));
                        return;
                    }
                    dialog(api, own, () =>
                    {
                        if (panel != null && Current == origin) (origin as IReloads)?.Reload();
                    });
                }
                catch (Exception e)
                {
                    if (AppDialog.Top == menu) { menu.Close(); Notices.Add(e.Message, error: true); }
                }
                finally { menu.List.SetEnabled(true); }
            }, outline: true);
            choice.name = name;
            menu.List.Add(choice);
        }
        Choice("Invite a team", "match-invite", FriendlyDialogs.Invite);
        Choice("Play a bot", "match-bot", FriendlyDialogs.PlayBot);
        menu.Open(compact ? null : play);
    }

    void ShowWaiting() => SetInvitations(FriendlyWatcher.Waiting);

    async void ReadBalance()
    {
        if (api == null) return;
        int read = ++balanceRead;
        try
        {
            var w = await api.Wallet();
            var id = clubId;
            if (id == null && w?.Clubs?.Count > 0) id = (await api.ManagerClubs()).FirstOrDefault()?.Id;
            if (read == balanceRead) ShowTotal(ActiveClub.Funds(w, id));
        }
        catch (Exception) { /* the last one read stays; the next page reads it again */ }
    }

    internal static long? Total(WalletOut w)
    {
        if (!WalletPage.Verified(w?.Wallet) || w.Clubs?.Any(c => !WalletPage.Verified(c)) == true) return null;
        decimal amount = w.Wallet.Total.Value + (w.Clubs?.Sum(c => (decimal)c.Total.Value) ?? 0);
        return amount <= long.MaxValue ? (long)amount : null;
    }

    internal void ShowTotal(WalletOut w)
    {
        ++balanceRead; // An earlier header request may still be in flight when the Wallet page attaches.
        total = Total(w);
        WriteTotal();
    }

    void WriteTotal()
    {
        if (total is not long n)
        {
            balanceText.text = "Tokens";
            balance.tooltip = "Wallet and club balances";
            return;
        }
        balanceText.text = narrow ? Fmt.Brief(n) : n.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);
        balance.tooltip = "Wallet and club balances · " + Fmt.Tokens(n);
    }

    /// <summary>Personal and active club balances, their total and the link to Wallet.</summary>
    internal async void ShowTokens()
    {
        if (api == null) { open?.Invoke("/wallet"); return; }
        if (ActiveSheet != null || AppDialog.Host == null) return;
        var menu = Sheet("Tokens", "coin");
        menu.List.Add(Kit.Wait("Loading the balances…"));
        if (Current is not WalletPage) menu.Foot("Go to Wallet", () => { menu.Close(); navigate(IndexOf("wallet")); });
        menu.Open(compact ? null : balance);
        int read = ++balanceRead;
        try
        {
            var wallet = api.Wallet();
            var clubs = api.ManagerClubs();
            await Task.WhenAll(wallet, clubs);
            var w = ActiveClub.Funds(wallet.Result, clubs.Result.FirstOrDefault()?.Id);
            if (read == balanceRead) ShowTotal(w);
            if (Total(w) is not long sum) throw new InvalidOperationException("Balance unavailable.");
            if (menu.parent == null) return;
            var names = (clubs.Result ?? new System.Collections.Generic.List<ClubOut>()).ToDictionary(c => c.Id, c => c.Name);
            menu.List.Clear();
            menu.List.Add(TokenRow("Your balance", w?.Wallet));
            foreach (var b in w?.Clubs ?? new System.Collections.Generic.List<BalanceOut>())
                menu.List.Add(TokenRow(names.TryGetValue(b.ClubId ?? "", out var n) ? n : $"Club {Fmt.Short(b.ClubId)}", b));
            var all = new VisualElement();
            all.AddToClassList("token-row");
            all.AddToClassList("token-all");
            all.Add(Kit.Text("Total", "token-name"));
            all.Add(Kit.Text(Fmt.Tokens(sum), "token-number"));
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

    internal void SetInvitations(int n)
    {
        foreach (var badge in invitationBadges)
        {
            badge.text = n > 99 ? "99+" : n.ToString();
            badge.style.display = n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    internal void SetOffer(bool available, int? count = null)
    {
        foreach (var badge in offerBadges)
        {
            badge.text = count.HasValue ? (count > 99 ? "99+" : count.ToString()) : "!";
            badge.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    internal void SetClub(string id, string name)
    {
        clubId = id;
        clubName.text = name;
        club.tooltip = name + " · Club details";
        club.style.display = id == null ? DisplayStyle.None : DisplayStyle.Flex;
    }

    internal void SetLive(bool active)
    {
        EnableInClassList("has-live", active);
        int matches = IndexOf("matches");
        items[matches].tooltip = shortcuts[Array.IndexOf(Primary, matches)].tooltip =
            active ? "Matches · Live now" : "Matches";
    }

    Button Item(int index, bool bottom)
    {
        var (path, glyph, label) = Destinations[index];
        var item = new Button(() => navigate(index)) { name = (bottom ? "dock-" : "rail-") + path, tooltip = label };
        item.AddToClassList("nav-item");
        var icon = P11Icons.Of(glyph, bottom ? 22 : 26);
        item.Add(icon);
        if (path == "matches") icon.Add(Decoration("watch-signal"));
        var text = Kit.Text(label, "nav-label");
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

    int PrimaryTab => selected == 0 || selected == 1 ? 8 : selected;

    internal void SelectTab(int tab)
    {
        selected = tab;
        wallet.EnableInClassList("on", tab == 3);
        account.EnableInClassList("on", tab == 6);
        int at = Array.IndexOf(Primary, PrimaryTab);
        if (at < 0)
        {
            foreach (var marker in new[] { railMarker, dockMarker })
            {
                marker.parent?.RemoveFromClassList("on");
                marker.RemoveFromHierarchy();
            }
            return;
        }
        Select(items[PrimaryTab], railMarker);
        Select(shortcuts[at], dockMarker);
        if (!compact) RevealSelection();
    }

    public void SetPage(int tab, VisualElement page)
    {
        CloseSheet();
        SelectTab(tab);
        watchOpener = null;
        content.Clear();
        content.Add(page);
        if (page is not WalletPage && balanceRead == 0) ReadBalance();
    }

    // Only Watch may temporarily cover another page. Keep the original panel and its inputs alive.
    internal void Preview(VisualElement page)
    {
        CloseSheet();
        // Preserve the measured viewport. display:none resets ScrollView offsets on the next layout.
        watchOpener = panel?.focusController?.focusedElement as Button;
        Current.style.visibility = Visibility.Hidden;
        page.AddToClassList("watch-preview");
        content.Add(page);
        SelectTab(0);
    }

    internal void Resume(int tab)
    {
        Current.RemoveFromHierarchy();
        Current.style.visibility = StyleKeyword.Null;
        SelectTab(tab);
        // Visibility is inherited. Restore keyboard focus after the page is visible again.
        var origin = Current;
        var target = watchOpener != null && origin.Contains(watchOpener) ? watchOpener : origin.Q<Button>("match-watch");
        watchOpener = null;
        if (target == null) return;
        void RestoreFocus()
        {
            if (Current == origin && target.panel == panel && panel.focusController.focusedElement == null &&
                AppDialog.Top == null) target.Focus();
        }
        // The first scheduled update can run before inherited styles have been recomputed.
        schedule.Execute(() =>
        {
            if (target.canGrabFocus) RestoreFocus();
            else schedule.Execute(RestoreFocus);
        });
    }

    void RevealSelection()
    {
        rail.schedule.Execute(() => {
            if (!compact && rail.contentViewport.layout.height > 0 && items[PrimaryTab] is Button item)
                rail.ScrollTo(item);
        });
    }

    void Resize(Vector2 size)
    {
        if (size.x <= 0 || size.y <= 0) return;
        bool bottom = size.x <= 1040;
        // A notification may open before the first layout pass. Only close it on a real breakpoint crossing.
        bool changed = measured && compact != bottom;
        measured = true;
        var focused = panel.focusController.focusedElement as VisualElement;
        bool restore = changed && focused != null && (rail.Contains(focused) || dock.Contains(focused));
        if (changed) CloseSheet();
        compact = bottom;
        EnableInClassList("with-dock", compact);
        // The same five shortcuts fit along the short edge with room for a full touch target each.
        bool sideDock = bottom && size.x >= 560 && size.y >= 5 * P11Design.Target && size.y <= 560 && size.x > size.y;
        EnableInClassList("side-dock", sideDock);
        EnableInClassList("narrow", size.x - (sideDock ? 72 : 0) <= 650);
        EnableInClassList("phone-header", size.x <= 470);
        EnableInClassList("small", size.x <= 365);
        // Leave room for Wallet, notifications and Account, then let the club name use the rest.
        club.style.maxWidth = size.x <= 470 ? new StyleLength(Mathf.Clamp(size.x - 194, 66, 220))
            : StyleKeyword.Null;
        // the top bar's buttons and Tokens before the name and the wordmark
        bool tightTop = size.x - (sideDock ? 72 : 0) <= 820;
        EnableInClassList("tight-top", tightTop);
        if (narrow != tightTop)
        {
            narrow = tightTop;
            WriteTotal();
        }
        EnableInClassList("low-frame", size.y <= 840);
        EnableInClassList("shallow", size.y <= 560);
        EnableInClassList("slim-rail", size.x <= 1220);
        if (!compact)
        {
            bool tight = size.y <= 649, shortRail = size.y <= 540;
            float pad = tight ? 6 : 18;
            float height = tight ? Mathf.Clamp((size.y - 64 - 2 * pad) / Primary.Length, 54, 74)
                : Mathf.Clamp(size.y * .106f, 74, 96);
            rail.contentContainer.style.paddingTop = rail.contentContainer.style.paddingBottom = pad;
            rail.EnableInClassList("short-rail", shortRail);
            foreach (int index in Primary)
            {
                var button = items[index];
                button.style.height = height;
                var icon = button.Q(className: "icon");
                icon.style.width = icon.style.height = shortRail ? 21 : tight ? 23 : 26;
                icon.style.marginBottom = shortRail ? 2 : tight ? 4 : 8;
            }
            RevealSelection();
        }
        if (restore) schedule.Execute(() =>
        {
            int at = Array.IndexOf(Primary, PrimaryTab);
            if (at >= 0) (compact ? shortcuts[at] : items[PrimaryTab]).Focus();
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

/// <summary>Shared dialog for Play, notifications and token balances.</summary>
sealed class ShellSheet : AppDialog
{
    public readonly ScrollView List = new ScrollView();
    public readonly bool Notifications;
    readonly VisualElement box = new VisualElement();
    readonly Button close;
    readonly Button clear;
    Button anchor;

    public ShellSheet(string title, string icon, bool notifications)
    {
        Notifications = notifications;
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
        clear = Kit.Button("Clear all", Notices.Clear, outline: true);
        if (notifications) box.Add(clear);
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
