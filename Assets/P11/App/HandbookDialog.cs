using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

internal sealed class HandbookDialog : AppDialog
{
    internal static void Open(ManagerProgress progress = null, bool stadium = false)
    {
        if (Host != null) new HandbookDialog(progress, stadium).Present();
    }

    HandbookDialog(ManagerProgress progress, bool stadium)
    {
        var head = SportsUI.Group("dialog-head", Kit.Text("Manager’s handbook", "dialog-title"),
            P11Icons.Action(P11Icons.Close, "Close handbook", Back, "dialog-close"));
        var search = new TextField { name = "guide-search" };
        search.textEdition.placeholder = "Search topics, e.g. condition";
        var sections = ManagerGuide.All.Select(t => t.Section).Distinct().ToList();
        sections.Insert(0, "All topics");
        var section = new DropdownField(sections, stadium ? sections.IndexOf(ManagerGuide.Commands.Section) : 0) { name = "guide-section" };
        var body = Kit.Scroll();
        body.AddToClassList("dialog-body");
        var box = SportsUI.Group("dialog", head, search, section, body);
        box.AddToClassList("handbook");
        if (progress?.Has(ManagerStep.Hidden) == true)
            box.Add(Kit.Link("Show Getting started on Home", () => { progress.Restore(); Back(); }));
        Add(box);
        P11Motion.Enter(box);
        RegisterCallback<ClickEvent>(e => { if (e.target == this) Back(); });
        RegisterCallback<NavigationCancelEvent>(e => { e.StopPropagation(); Back(); });

        void Filter()
        {
            var words = search.value?.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
            body.Clear();
            body.scrollOffset = Vector2.zero;
            string group = null;
            foreach (var t in ManagerGuide.All)
            {
                if (section.index > 0 && section.value != t.Section) continue;
                string entry = $"{t.Section} {t.Title} {t.Tip} {t.Detail}";
                if (words.Any(word => entry.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0)) continue;
                if (group != t.Section)
                {
                    group = t.Section;
                    body.Add(Kit.Text(group.ToUpperInvariant(), "home-kicker"));
                }
                body.Add(SportsUI.Group("guide-entry", Kit.Text(t.Title, "player-name"),
                    Kit.Text(t.Tip, "wrap"), Kit.Text(t.Detail, "muted")));
            }
            if (group == null) body.Add(Kit.Text("No topics found. Try fewer words or choose All topics.", "wrap"));
        }
        search.RegisterValueChangedCallback(_ => Filter());
        section.RegisterValueChangedCallback(_ => Filter());
        Filter();
    }
}
