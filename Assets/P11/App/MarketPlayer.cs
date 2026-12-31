using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using P11.Protocol.Rest;
using UnityEngine.UIElements;

/// <summary>Read-only scouting from a listing. Keep the current filters and scroll position underneath.</summary>
sealed class MarketPlayer : AppDialog
{
    internal static void Show(P11Rest api, ListingOut listing, string terms, string price, Action offer)
    {
        if (Host == null) return;
        var dialog = new MarketPlayer(api, listing, terms, price, offer);
        dialog.Present();
    }

    MarketPlayer(P11Rest api, ListingOut listing, string terms, string price, Action offer)
    {
        var title = Kit.Text(listing.PlayerName, "dialog-title");
        title.enableRichText = false;
        var box = SportsUI.Group("dialog", SportsUI.Group("dialog-head", title));
        box.AddToClassList("scout");
        var body = Kit.Scroll();
        body.AddToClassList("dialog-body");
        body.Add(Kit.Text(terms, "muted"));
        body.Add(Kit.Text(price, "listing-price"));
        var actions = SportsUI.Group("dialog-actions", Kit.Button("Close", Dismiss, outline: true));
        body.Add(new Loaded<PlayerOut>(async () =>
        {
            var player = await api.GetPlayer(listing.PlayerId);
            if (player?.Id != listing.PlayerId) throw new InvalidOperationException("Player details unavailable.");
            return player;
        }, player =>
        {
            if (offer != null && actions.childCount == 1)
                actions.Add(Kit.Button("Offer", () => { Dismiss(); offer(); }));
            return Scout(api, player);
        }, "Loading player…"));
        box.Add(body);
        box.Add(actions);
        Add(box);
        RegisterCallback<ClickEvent>(e => { if (e.target == this) Dismiss(); });
    }

    static VisualElement Scout(P11Rest api, PlayerOut player)
    {
        var bio = SportsUI.Group("identity-copy",
            Kit.Text(SportsUI.Words(player.RoleId), "player-name"),
            SportsUI.Group("nationality", TeamFlag.Of(player.Nationality, null, false),
                Countries.Caption(api, player.Nationality, "squad-detail")));
        if (player.HeightCm != null) bio.Add(Kit.Text($"{player.HeightCm} cm", "squad-detail"));
        var banner = SportsUI.Group("identity-banner", bio,
            new FacePortrait(player.Face, 92, null, player.RoleId == "goalkeeper", false));
        FootballArt.Pitch(banner);
        var summary = SportsUI.Group("scout-stats", banner, SportsUI.Group("profile-metrics",
            SportsUI.Metric("Score", player.TotalScore?.ToString() ?? "–"),
            SportsUI.Metric("Age", player.Age is double age ? Fmt.Years(age).ToString() : "–"),
            SportsUI.Metric("Condition", player.Condition == null ? "–" : Fmt.Condition(Fmt.Billionths(player.Condition)))));
        if (!string.IsNullOrEmpty(player.BestRoleId))
            summary.Add(Kit.Text($"Best role · {SportsUI.Words(player.BestRoleId)}", "wrap"));
        if (player.Abilities is JObject values && values.Count > 0)
        {
            summary.Add(Kit.Heading("Top abilities"));
            var best = values.Properties().Select(a => (a.Name, score: PlayerPage.Ability(values, a.Name)))
                .OrderByDescending(a => a.score).Take(4);
            foreach (var ability in best)
                summary.Add(SportsUI.Group("profile-detail", Kit.Text(SportsUI.Words(ability.Name), "detail-name"),
                    Kit.Text(ability.score.ToString(), "squad-detail")));
        }
        return summary;
    }
}
