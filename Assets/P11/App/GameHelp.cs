using UnityEngine;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;

/// <summary>One non-modal explanation above the page, outside its scroll and clipping bounds.</summary>
internal sealed class GameHelp : VisualElement
{
    readonly Button owner;
    bool pinned;
    IVisualElementScheduledItem leave;

    internal static Button Icon(string title, string explanation)
    {
        Button button = null;
        GameHelp tip = null;
        IVisualElementScheduledItem hover = null;
        void Show(bool pin)
        {
            hover?.Pause();
            if (button.panel == null || !button.canGrabFocus || !button.visible) return;
            if (tip == null)
            {
                var root = button.parent;
                while (root != null && !root.ClassListContains("p11")) root = root.parent;
                if (root == null) return;
                var previous = root.Q<GameHelp>();
                if (!pin && previous?.pinned == true) return;
                previous?.Close();
                tip = new GameHelp(root, button, title, explanation);
                tip.RegisterCallback<DetachFromPanelEvent>(_ => tip = null);
                root.Add(tip);
            }
            tip.leave?.Pause();
            if (pin) tip.pinned = true;
        }

        button = P11Icons.Action(P11Icons.Info, "About " + title, () =>
        {
            if (tip?.pinned == true) tip.Close();
            else Show(true);
        }, "help-button");
        button.RegisterCallback<PointerEnterEvent>(e =>
        {
            if (e.pointerType != PointerType.mouse || e.pressedButtons != 0) return;
            if (tip != null) tip.leave?.Pause();
            else hover = button.schedule.Execute(() => Show(false)).StartingIn(220);
        });
        button.RegisterCallback<PointerLeaveEvent>(e =>
        {
            if (e.pointerType != PointerType.mouse) return;
            hover?.Pause();
            tip?.Leave();
        });
        button.RegisterCallback<FocusEvent>(_ => Show(false));
        button.RegisterCallback<DetachFromPanelEvent>(_ =>
        {
            hover?.Pause();
            tip?.Close();
        });
        return button;
    }

    GameHelp(VisualElement root, Button owner, string title, string explanation)
    {
        this.owner = owner;
        var events = root.panel.visualTree;
        AddToClassList("help-card");
        owner.AddToClassList("help-open");
        Add(Kit.Text(title, "help-title"));
        Add(Kit.Text(explanation, "help-copy"));
        var safe = Phone.On ? root.WorldToLocal(Phone.SafeBounds) : root.contentRect;
        style.width = Mathf.Min(340, safe.width - 16);
        RegisterCallback<GeometryChangedEvent>(e =>
        {
            var anchor = root.WorldToLocal(owner.worldBound);
            float w = e.newRect.width, h = e.newRect.height;
            float below = anchor.yMax + 4;
            float y = below + h <= safe.yMax - 8 ? below : anchor.yMin - h - 4;
            // Leave a vertical stack of icons reachable when the panel has room.
            float x = anchor.center.x - w / 2;
            if (anchor.xMin - w - 4 >= safe.xMin + 8) x = anchor.xMin - w - 4;
            else if (anchor.xMax + 4 + w <= safe.xMax - 8) x = anchor.xMax + 4;
            style.left = Mathf.Clamp(x, safe.xMin + 8, safe.xMax - w - 8);
            style.top = Mathf.Clamp(y, safe.yMin + 8, safe.yMax - h - 8);
        });
        P11Motion.Enter(this);
        RegisterCallback<PointerEnterEvent>(_ => leave?.Pause());
        RegisterCallback<PointerLeaveEvent>(_ => Leave());
        events.RegisterCallback<PointerDownEvent>(Outside, TrickleDown.TrickleDown);
        events.RegisterCallback<FocusInEvent>(Outside, TrickleDown.TrickleDown);
        events.RegisterCallback<WheelEvent>(Scroll, TrickleDown.TrickleDown);
        events.RegisterCallback<KeyDownEvent>(Key, TrickleDown.TrickleDown);
        events.RegisterCallback<NavigationCancelEvent>(Cancel, TrickleDown.TrickleDown);
        root.RegisterCallback<GeometryChangedEvent>(Resize);
        Phone.SafeAreaChanged += Close;
        // A tab can be hidden without detaching it. Touch scrolling also moves the anchor.
        var bounds = owner.worldBound;
        schedule.Execute(() =>
        {
            if (owner.worldBound != bounds || !owner.canGrabFocus || !owner.visible) Close();
        }).Every(100);
        RegisterCallback<DetachFromPanelEvent>(_ =>
        {
            owner.RemoveFromClassList("help-open");
            events.UnregisterCallback<PointerDownEvent>(Outside, TrickleDown.TrickleDown);
            events.UnregisterCallback<FocusInEvent>(Outside, TrickleDown.TrickleDown);
            events.UnregisterCallback<WheelEvent>(Scroll, TrickleDown.TrickleDown);
            events.UnregisterCallback<KeyDownEvent>(Key, TrickleDown.TrickleDown);
            events.UnregisterCallback<NavigationCancelEvent>(Cancel, TrickleDown.TrickleDown);
            root.UnregisterCallback<GeometryChangedEvent>(Resize);
            Phone.SafeAreaChanged -= Close;
        });
    }

    // Allow the mouse to cross the gap and rest over the explanation.
    void Leave()
    {
        leave?.Pause();
        if (!pinned) leave = schedule.Execute(Close).StartingIn(160);
    }

    void Outside(EventBase e)
    {
        if (e.target is VisualElement target && target != owner && !owner.Contains(target) &&
            target != this && !Contains(target)) Close();
    }

    void Scroll(WheelEvent _) => Close();
    void Resize(GeometryChangedEvent _) => Close();
    void Key(KeyDownEvent e) { if (e.keyCode == KeyCode.Escape) Cancel(e); }

    void Cancel(EventBase e)
    {
        e.StopImmediatePropagation();
        AppDialog.ClosedFrame = Time.frameCount;
        Close();
    }

    void Close() => RemoveFromHierarchy();

    internal static bool Dismiss(VisualElement root)
    {
        var tip = root.Q<GameHelp>();
        if (tip == null) return false;
        tip.Close();
        return true;
    }
}
