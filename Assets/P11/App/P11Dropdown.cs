using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Unity mounts runtime dropdowns beside the UIDocument, directly on its panel.</summary>
internal static class P11Dropdown
{
    internal static void Watch(VisualElement root)
    {
        if (root.panel != null) Install(root.panel);
        root.RegisterCallback<AttachToPanelEvent>(e => Install(e.destinationPanel));
    }

    static void Install(IPanel panel)
    {
        panel.visualTree.RegisterCallback<FocusInEvent>(OnFocus, TrickleDown.TrickleDown);
    }

    static void OnFocus(FocusInEvent evt)
    {
        // The menu focuses its scroll content on open, and again after keyboard navigation.
        var target = evt.target as VisualElement;
        var list = target?.GetFirstAncestorOfType<ScrollView>();
        if (list == null || target != list.contentContainer ||
            !list.ClassListContains(GenericDropdownMenu.containerInnerUssClassName) ||
            list.ClassListContains("p11-options")) return;

        list.RegisterCallback<DetachFromPanelEvent>(_ => AppDialog.ClosedFrame = Time.frameCount);
        list.AddToClassList("p11-options");
        list.verticalScroller.AddToClassList("p11-scrollbar");
        list.mode = ScrollViewMode.Vertical;
        list.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        var input = evt.relatedTarget as VisualElement;
        var field = input?.GetFirstAncestorOfType<DropdownField>();
        if (field == null) input = null;
        var rows = list.Query(className: GenericDropdownMenu.itemUssClassName).ToList();
        if (rows.Count == 0) return;
        if (field != null && field.choices.Count == rows.Count) Keyboard(list, field, rows);
        // a field that draws its own rows (the Tactics' Players, P11 todo 2.33a)
        var drawn = field?.userData as System.Func<int, VisualElement>;
        if (drawn != null && field.choices.Count == rows.Count)
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].AddToClassList("drawn-option");
                rows[i].Add(drawn(i));
            }

        void Layout()
        {
            var box = list.parent;
            var safe = Phone.On ? Phone.SafeBounds : list.panel.visualTree.worldBound;
            box.style.maxWidth = safe.width;
            // A short payment form puts its labels beside the inputs. Give long options room.
            if (drawn != null) box.style.minWidth = Mathf.Min(480, safe.width - 16);
            else if (Phone.On) box.style.minWidth = Mathf.Min(288, safe.width - 32);
            list.schedule.Execute(() => Fit(list, input, safe, rows));
        }
        Layout();
        if (Phone.On)
        {
            // Phone applies its new padding in the same frame. Wait for the field to move.
            void Refit() => list.schedule.Execute(Layout);
            Phone.SafeAreaChanged += Refit;
            list.RegisterCallback<DetachFromPanelEvent>(_ => Phone.SafeAreaChanged -= Refit);
        }
    }

    // Native menus start from the pointer hover, which can be a different row or absent.
    // Keep an uncommitted keyboard cursor. Pointer interaction and Escape stay native.
    static void Keyboard(ScrollView list, DropdownField field, List<VisualElement> rows)
    {
        int cursor = -1;
        bool nativeMove = false;
        void Clear()
        {
            if (cursor < 0) return;
            rows[cursor].RemoveFromClassList("option-focus");
            list.RemoveFromClassList("keyboard-options");
            cursor = -1;
        }

        list.RegisterCallback<PointerDownEvent>(_ => Clear(), TrickleDown.TrickleDown);
        list.RegisterCallback<PointerMoveEvent>(_ => Clear(), TrickleDown.TrickleDown);
        list.RegisterCallback<KeyDownEvent>(e =>
        {
            if (e.keyCode != KeyCode.Home && e.keyCode != KeyCode.End) return;
            Clear();
            nativeMove = true;
        }, TrickleDown.TrickleDown);
        list.RegisterCallback<NavigationMoveEvent>(e =>
        {
            if (e.direction != NavigationMoveEvent.Direction.Up && e.direction != NavigationMoveEvent.Direction.Down) return;
            e.StopImmediatePropagation();
            list.focusController.IgnoreEvent(e);
            int step = e.direction == NavigationMoveEvent.Direction.Up ? -1 : 1;
            int at = nativeMove ? rows.FindIndex(row => row.hasHoverPseudoState) : cursor;
            nativeMove = false;
            if (at < 0) at = field.index;
            int next = at < 0 && step < 0 ? rows.Count - 1 : Mathf.Clamp(at + step, 0, rows.Count - 1);
            Clear();
            cursor = next;
            list.AddToClassList("keyboard-options");
            rows[cursor].AddToClassList("option-focus");
            list.ScrollTo(rows[cursor]);
        }, TrickleDown.TrickleDown);
        list.RegisterCallback<NavigationSubmitEvent>(e =>
        {
            if (cursor < 0) return;
            e.StopImmediatePropagation();
            // Ask the native menu to dismiss and restore focus without firing its hover action.
            using var close = NavigationCancelEvent.GetPooled();
            list.contentContainer.SendEvent(close);
            field.index = cursor;
        }, TrickleDown.TrickleDown);
    }

    const int MaxVisibleRows = 8;
    const float Gap = 4;
    const float Edge = 2;

    static void Fit(ScrollView list, VisualElement input, Rect safe, List<VisualElement> rows)
    {
        var box = list.parent;
        var bounds = box.worldBound;
        var field = input?.worldBound ?? bounds;
        bool above = input == null ? bounds.yMin <= Gap : bounds.center.y < field.center.y;
        float top = safe.yMin + Edge, bottom = safe.yMax - Edge;
        float up = input == null ? bounds.yMax : field.yMin - Gap;
        float down = input == null ? bounds.yMin : field.yMax + Gap;
        float border = box.resolvedStyle.borderTopWidth + box.resolvedStyle.borderBottomWidth;
        // Prefer Unity's side unless the other side can prevent a one-row viewport.
        if (input != null && rows.Count > 1 &&
            (above ? up - top : bottom - down) < rows[0].layout.height + rows[1].layout.height + border)
            above = up - top > bottom - down;

        float room = (above ? up - top : bottom - down) - border;
        // Grow around the selection using measured heights, including wrapped labels.
        int first = rows.FindIndex(row => row.ClassListContains("option-focus"));
        if (first < 0) first = Mathf.Max(0, rows.FindIndex(row => row.hasCheckedPseudoState));
        int last = first;
        float height = rows[first].layout.height;
        while (last - first + 1 < MaxVisibleRows)
        {
            bool before = first > 0 && height + rows[first - 1].layout.height <= room;
            bool after = last + 1 < rows.Count && height + rows[last + 1].layout.height <= room;
            if (!before && !after) break;
            if (after && (!before || (last - first) % 2 == 0)) height += rows[++last].layout.height;
            else height += rows[--first].layout.height;
        }
        list.style.maxHeight = Mathf.Min(height, bottom - top - border);
        list.schedule.Execute(() =>
        {
            var rect = box.worldBound;
            float y = Mathf.Clamp(above ? up - rect.height : down, top, bottom - rect.height);
            float inset = Phone.On ? Mathf.Clamp((safe.width - rect.width) / 2, 0, 16) : 0;
            float x = Mathf.Clamp(field.xMin, safe.xMin + inset, safe.xMax - inset - rect.width);
            var offset = box.resolvedStyle.translate;
            box.style.translate = new Translate(offset.x + x - rect.xMin, offset.y + y - rect.yMin);
            list.scrollOffset = new Vector2(0, rows[first].layout.yMin);
        });
    }
}
