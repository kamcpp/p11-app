// The Club Finder dialog (P11 todo 1.5.67, ADR-0388, ADR-0389), as the web's: a search of a Club's name or city, the
// quick tags, and a grid of Clubs with a Team of the playing Team's kind; a row's click chooses it.
using System.Threading.Tasks;
using P11.Protocol;
using P11.Protocol.Rest;
using UnityEngine.UIElements;

public sealed class ClubFinderDialog : AppDialog
{
    readonly P11Rest api;
    readonly string team;
    readonly TextField query;
    readonly ScrollView grid;
    readonly VisualElement tags;
    readonly TaskCompletionSource<FinderRow> chosen = new TaskCompletionSource<FinderRow>();
    string tag = "all";
    int asked;
    IVisualElementScheduledItem typing;

    ClubFinderDialog(P11Rest api, string team)
    {
        this.api = api;
        this.team = team;
        var box = new VisualElement();
        box.AddToClassList("dialog");
        P11Motion.Enter(box);
        box.AddToClassList("finder");
        RegisterCallback<GeometryChangedEvent>(_ =>
            box.EnableInClassList("short-finder", contentRect.height <= 440 && contentRect.width >= 480));
        var head = new VisualElement();
        head.AddToClassList("dialog-head");
        head.Add(Kit.Text("Club Finder", "dialog-title"));
        head.Add(P11Icons.Action(P11Icons.Close, "Close dialog", () => Close(null), "dialog-close"));
        box.Add(head);
        query = Kit.Field("A Club's name or city");
        query.RegisterValueChangedCallback(e =>
        {
            typing?.Pause();
            typing = schedule.Execute(() => _ = Load()).StartingIn(250);
        });
        box.Add(query);
        tags = new VisualElement();
        tags.AddToClassList("finder-tags");
        box.Add(tags);
        var header = Line("", "Club", "City", "Country", "Level");
        header.AddToClassList("finder-header");
        box.Add(header);
        grid = new ScrollView();
        grid.AddToClassList("finder-grid");
        box.Add(grid);
        Add(box);
        DrawTags();
        _ = Load();
    }

    /// <summary>The row chosen, or null when closed.</summary>
    public static Task<FinderRow> Show(P11Rest api, string team)
    {
        if (Host == null) return Task.FromResult<FinderRow>(null);
        var d = new ClubFinderDialog(api, team);
        d.Present();
        return d.chosen.Task;
    }

    public override void Back() => Close(null);

    void Close(FinderRow r)
    {
        Dismiss();
        chosen.TrySetResult(r);
    }

    void DrawTags()
    {
        foreach (var (t, words) in ClubFinder.Tags)
        {
            var b = Kit.Chip(words, t == tag, () => { tag = t; _ = Load(); });
            b.AddToClassList("finder-tag");
            tags.Add(b);
        }
    }

    static VisualElement Line(string country, string club, string city, string countryWords, string level)
    {
        var row = new VisualElement();
        row.AddToClassList("finder-row");
        var flag = string.IsNullOrEmpty(country) ? new VisualElement() : TeamFlag.Of(country, null);
        flag.style.width = 19;
        flag.style.height = 14;
        flag.AddToClassList("finder-flag");
        row.Add(flag);
        row.Add(Kit.Text(club, "finder-club"));
        row.Add(Kit.Text(city, "finder-city"));
        row.Add(Kit.Text(countryWords, "finder-country"));
        row.Add(Kit.Text(level, "finder-level"));
        return row;
    }

    async Task Load()
    {
        var n = ++asked;
        try
        {
            var rows = await api.ClubFinder(team, query.value.Trim(), tag, 100);
            if (n != asked) return;
            grid.Clear();
            // the server refused (an older server without the Club Finder answers 404): said, not a crash
            if (rows == null)
            {
                grid.Add(Kit.Text("The server did not answer the Club Finder; try again later.", "error"));
                return;
            }
            // A friendly against another owned club can charge both clubs.
            rows.RemoveAll(r => r.Mine == true);
            if (rows.Count == 0) grid.Add(Kit.Text("No Club found", "muted"));
            foreach (var r in rows)
            {
                var (club, city, country, level) = ClubFinder.Cells(r);
                var line = Line(r.Country, club, city, country, level);
                line.AddToClassList("finder-pick");
                var picked = r;
                line.RegisterCallback<ClickEvent>(_ => Close(picked));
                grid.Add(line);
            }
        }
        catch (System.Exception e)
        {
            if (n != asked) return;
            grid.Clear();
            grid.Add(Kit.Text(e.Message, "error"));
        }
    }
}
