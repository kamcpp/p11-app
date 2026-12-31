using UnityEngine;
using UnityEngine.UIElements;

/// <summary>One focus scope per dialog, including dialogs opened over another dialog.</summary>
public abstract class AppDialog : VisualElement
{
    public static VisualElement Host;
    VisualElement opener;
    Label title;
    VisualElement last;

    /// <summary>The frame in which a dialog or a list of choices last closed: one press of back closes one thing.</summary>
    internal static int ClosedFrame = -1;

    /// <summary>What Android's back does to it: closes it, as its own Cancel or its close button does.</summary>
    public virtual void Back() => Dismiss();

    protected AppDialog()
    {
        AddToClassList("dialog-dim");
        Phone.Pad(this);
    }

    // The host can also contain bell menus. Only its last dialog owns keyboard input.
    public static AppDialog Top
    {
        get
        {
            if (Host != null)
                for (int i = Host.childCount - 1; i >= 0; i--)
                    if (Host[i] is AppDialog dialog) return dialog;
            return null;
        }
    }

    protected void Present(VisualElement preferred = null)
    {
        opener = Host.focusController?.focusedElement as VisualElement;
        title = this.Q<Label>(className: "dialog-title");
        title.focusable = true;
        title.tabIndex = -1;
        // An automatic text focus would open the software keyboard on phones.
        Host.Add(this);
        var target = preferred ?? (Phone.On ? null : this.Q<TextField>());
        if (target != null && target.canGrabFocus && target.style.display != DisplayStyle.None)
            target.Focus();
        else
            title.Focus();
    }

    protected void Dismiss()
    {
        ClosedFrame = Time.frameCount;
        bool restore = Top == this;
        RemoveFromHierarchy();
        if (!restore) return;
        var parentDialog = Top;
        if (opener?.panel != null && opener.canGrabFocus && !(Phone.On && opener is TextField)
            && (parentDialog == null || parentDialog.Contains(opener)))
            opener.Focus();
        else
            parentDialog?.Refocus();
    }

    void Refocus()
    {
        if (last != null && Contains(last) && last.canGrabFocus && !(Phone.On && last is TextField))
            last.Focus();
        else
            title.Focus();
    }

    static bool IsControl(VisualElement element) =>
        element is Button || element is TextField || element is DropdownField || element is Toggle;

    // Keep popups created above the document (e.g. a DropdownField's list) under Unity's control.
    internal static void Watch(VisualElement root)
    {
        root.RegisterCallback<FocusInEvent>(e =>
        {
            var dialog = Top;
            if (dialog == null || dialog.panel != root.panel || !(e.target is VisualElement target)) return;
            if (!dialog.Contains(target))
            {
                dialog.Refocus();
                return;
            }
            // FocusIn reports the inner text or arrow. Track the entire field, including its label.
            for (var el = target; el != null && el != dialog; el = el.parent)
                if (IsControl(el)) { target = el; break; }
            dialog.last = target;
            var scroll = target.GetFirstAncestorOfType<ScrollView>();
            if (scroll != null && dialog.Contains(scroll))
                target.schedule.Execute(() =>
                {
                    if (target.panel != null && target.focusController.focusedElement == target &&
                        scroll.contentContainer.Contains(target)) scroll.ScrollTo(target);
                });
        });
        root.RegisterCallback<NavigationSubmitEvent>(Guard, TrickleDown.TrickleDown);
        root.RegisterCallback<KeyDownEvent>(Guard, TrickleDown.TrickleDown);
        root.RegisterCallback<NavigationMoveEvent>(e =>
        {
            var dialog = Top;
            if (dialog == null || dialog.panel != root.panel) return;
            if (e.direction != NavigationMoveEvent.Direction.Next &&
                e.direction != NavigationMoveEvent.Direction.Previous) return;
            var controls = dialog.Query().Where(el => IsControl(el) && el.tabIndex >= 0 && el.canGrabFocus).ToList();
            if (controls.Count == 0) return;
            int at = controls.IndexOf(root.focusController.focusedElement as VisualElement);
            bool next = e.direction == NavigationMoveEvent.Direction.Next;
            if (at >= 0 && at != (next ? controls.Count - 1 : 0)) return;
            root.focusController.IgnoreEvent(e);
            e.StopImmediatePropagation();
            controls[next ? 0 : controls.Count - 1].Focus();
        }, TrickleDown.TrickleDown);
    }

    static void Guard(EventBase e)
    {
        var dialog = Top;
        if (dialog == null || !(e.target is VisualElement target) ||
            dialog.panel != target.panel || dialog.Contains(target)) return;
        e.StopImmediatePropagation();
        dialog.Refocus();
    }
}
