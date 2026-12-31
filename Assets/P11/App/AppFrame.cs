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
        ("invitations", P11Icons.Invitations, "Invitations"),
        ("clubs", P11Icons.Clubs, "Clubs"),
        ("wallet", P11Icons.Wallet, "Wallet"),
        ("leagues", P11Icons.Leagues, "Leagues and Cups"),
        ("market", P11Icons.Market, "Market"),
        ("account", P11Icons.Account, "Account")
    };
    public static int IndexOf(string path) => Array.FindIndex(Destinations, item => item.path == path);

    static readonly int[] Primary = { 0, 2, 4, 5 };
    static readonly int[] Secondary = { 1, 3, 6 };

    readonly Action<int> navigate;
    readonly Action<string> open;
    readonly VisualElement content = new VisualElement();
    readonly ScrollView rail = new ScrollView();
    readonly VisualElement dock = new VisualElement();
    internal readonly VisualElement NoticeSlot = new VisualElement();
    readonly Button bell;
    readonly Label count;
    readonly Button more;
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
        NoticeSlot.AddToClassList("notice-slot");
        header.Add(NoticeSlot);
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
        Add(body);
        dock.AddToClassList("dock");
        for (int i = 0; i < Primary.Length; i++)
            dock.Add(shortcuts[i] = Item(Primary[i], true));
        more = Item(-1, true);
        dock.Add(more);
        Add(dock);

        RegisterCallback<GeometryChangedEvent>(e => Resize(e.newRect.size));
        RegisterCallback<AttachToPanelEvent>(_ => { Notices.Changed += RefreshBell; RefreshBell(); });
        RegisterCallback<DetachFromPanelEvent>(_ => { Notices.Changed -= RefreshBell; CloseSheet(); });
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
        item.Add(icon);
        var text = Kit.Text(bottom && index == 4 ? "Leagues" : label, "nav-label");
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
        selected = tab;
        Select(items[selected], railMarker);
        Select(CurrentShortcut(), dockMarker);
        content.Clear();
        content.Add(page);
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
        bool restore = changed && (ActiveSheet?.Notifications == false ||
            (focused != null && (rail.Contains(focused) || dock.Contains(focused))));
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
            float height = tight ? Mathf.Clamp((size.y - 64 - 2 * pad) / items.Length, 54, 74)
                : Mathf.Clamp(size.y * .106f, 74, 96);
            rail.contentContainer.style.paddingTop = rail.contentContainer.style.paddingBottom = pad;
            rail.EnableInClassList("short-rail", shortRail);
            foreach (var button in items)
            {
                button.style.height = height;
                var icon = button.Q(className: "icon");
                icon.style.width = icon.style.height = shortRail ? 21 : tight ? 23 : 26;
                icon.style.marginBottom = shortRail ? 2 : tight ? 4 : 8;
            }
            RevealSelection();
        }
        if (restore) schedule.Execute(() =>
        {
            (compact ? CurrentShortcut() : items[selected]).Focus();
        });
    }

    public void CloseSheet() => ActiveSheet?.Close();

    ShellSheet Sheet(bool notifications)
    {
        var menu = new ShellSheet(notifications);
        currentSheet = menu;
        menu.RegisterCallback<DetachFromPanelEvent>(_ => { if (currentSheet == menu) currentSheet = null; });
        return menu;
    }

    void ShowMore()
    {
        if (ActiveSheet != null || !compact || AppDialog.Host == null) return;
        var menu = Sheet(notifications: false);
        foreach (int i in Secondary)
        {
            var d = Destinations[i];
            var row = new Button(() => { menu.Close(); navigate(i); }) { name = "more-" + d.path, tooltip = d.label };
            row.AddToClassList("more-option");
            row.EnableInClassList("on", i == selected);
            row.Add(P11Icons.Of(d.icon));
            row.Add(Kit.Text(d.label, "option-label"));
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
    }

    void ShowNotifications()
    {
        if (ActiveSheet != null || AppDialog.Host == null) return;
        var menu = Sheet(notifications: true);
        menu.UpdateNotices(open);
        menu.Open(compact ? null : bell);
        menu.schedule.Execute(Notices.ReadAll).StartingIn(1000);
    }
}

/// <summary>One focus scope for the dock's More sheet and the notification list.</summary>
sealed class ShellSheet : AppDialog
{
    public readonly ScrollView List = new ScrollView();
    public readonly bool Notifications;
    readonly VisualElement box = new VisualElement();
    readonly Button close;
    readonly Button clear;
    Button anchor;

    public ShellSheet(bool notifications)
    {
        Notifications = notifications;
        string title = notifications ? "Notifications" : "More";
        AddToClassList("shell-sheet");
        box.AddToClassList("sheet-box");
        var head = new VisualElement();
        head.AddToClassList("sheet-head");
        if (Notifications) head.Add(P11Icons.Of(P11Icons.Bell));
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
