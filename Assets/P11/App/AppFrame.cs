using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>The signed-in shell. Page changes replace the content, leaving the navigation mounted.</summary>
public sealed class AppFrame : VisualElement
{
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
    readonly Button bell;
    readonly Label count;
    readonly Button club, watch, wallet, account;
    readonly Label clubName;
    readonly Label[] invitationBadges, offerBadges;
    readonly VisualElement live;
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

    public AppFrame(string username, Action<int> navigate, Action<string> open)
    {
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
            var button = new Button(() => open("/" + path)) { name = "header-" + path, tooltip = title };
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
        header.Add(NoticeSlot);
        watch = Tool("watch", P11Icons.Watch, "Watch");
        watch.Add(Kit.Text("Watch"));
        live = Decoration("watch-signal");
        watch.Add(live);
        SetLive(false);
        wallet = Tool("wallet", P11Icons.Wallet, "Wallet");
        wallet.Add(Kit.Text("Wallet"));
        bell = P11Icons.Action(P11Icons.Bell, "Notifications", ShowNotifications, "bell");
        count = Kit.Text("", "bell-unread");
        count.pickingMode = PickingMode.Ignore;
        bell.Add(count);
        header.Add(bell);
        account = Tool("account", null, "Account");
        var user = Kit.Text(string.IsNullOrEmpty(username) ? "Account" : username, "manager-name");
        user.enableRichText = false;
        account.Add(user);
        Add(header);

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
        RegisterCallback<AttachToPanelEvent>(_ => { Notices.Changed += RefreshBell; RefreshBell(); });
        RegisterCallback<DetachFromPanelEvent>(_ => { Notices.Changed -= RefreshBell; CloseSheet(); });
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
        live.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
        watch.tooltip = active ? "Watch · Live now" : "Watch";
    }

    Button Item(int index, bool bottom)
    {
        var (path, glyph, label) = Destinations[index];
        var item = new Button(() => navigate(index)) { name = (bottom ? "dock-" : "rail-") + path, tooltip = label };
        item.AddToClassList("nav-item");
        var icon = P11Icons.Of(glyph, bottom ? 22 : 26);
        item.Add(icon);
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
        watch.EnableInClassList("on", tab == 0);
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
        content.Clear();
        content.Add(page);
    }

    // Only Watch may temporarily cover another page. Keep the original panel and its inputs alive.
    internal void Preview(VisualElement page)
    {
        CloseSheet();
        // Preserve the measured viewport. display:none resets ScrollView offsets on the next layout.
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
        watch.Focus();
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
        EnableInClassList("small", size.x <= 365);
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

    ShellSheet Sheet()
    {
        var menu = new ShellSheet();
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
        ActiveSheet?.UpdateNotices(open);
    }

    void ShowNotifications()
    {
        if (ActiveSheet != null || AppDialog.Host == null) return;
        var menu = Sheet();
        menu.UpdateNotices(open);
        menu.Open(compact ? null : bell);
        menu.schedule.Execute(Notices.ReadAll).StartingIn(1000);
    }
}

/// <summary>Keyboard focus scope for notifications.</summary>
sealed class ShellSheet : AppDialog
{
    public readonly ScrollView List = new ScrollView();
    readonly VisualElement box = new VisualElement();
    readonly Button close;
    readonly Button clear;
    Button anchor;

    public ShellSheet()
    {
        const string title = "Notifications";
        AddToClassList("shell-sheet");
        box.AddToClassList("sheet-box");
        var head = new VisualElement();
        head.AddToClassList("sheet-head");
        head.Add(P11Icons.Of(P11Icons.Bell));
        head.Add(Kit.Text(title, "dialog-title"));
        close = P11Icons.Action(P11Icons.Close, "Close " + title, Close);
        head.Add(close);
        box.Add(head);
        List.AddToClassList("sheet-list");
        List.verticalScroller.AddToClassList("p11-scrollbar");
        box.Add(List);
        clear = Kit.Button("Clear all", Notices.Clear, outline: true);
        box.Add(clear);
        Add(box);
        RegisterCallback<ClickEvent>(e => { if (e.target == this) Close(); });
        RegisterCallback<NavigationCancelEvent>(e => { e.StopPropagation(); Close(); });
        RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) { e.StopPropagation(); Close(); } });
        RegisterCallback<GeometryChangedEvent>(_ => Place());
    }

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
