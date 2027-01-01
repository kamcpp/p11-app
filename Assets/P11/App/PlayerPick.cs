// A Player chosen for a substitution (P11 todo 2.6l): the chosen one's card, and under it, once pressed, a card for each. A card is one
// low row: the shirt number, the name over the role, and the Stamina and the Condition as they are now.
using System;
using System.Collections.Generic;
using System.Linq;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class PlayerPick : VisualElement
{
    /// <summary>A Player's Stamina and Condition now, 0 to 1; null where not known.</summary>
    public delegate (float? stamina, float? condition) Reading(PlayerOut player);

    readonly Reading reading;
    readonly List<PlayerOut> players;
    readonly VisualElement list = new VisualElement();
    readonly Button head;
    readonly List<(PlayerOut player, Card card)> cards = new List<(PlayerOut, Card)>();
    Card chosenCard;

    /// <summary>Who is chosen; null nobody.</summary>
    public PlayerOut Chosen { get; private set; }
    /// <summary>The cards came or went.</summary>
    public event Action<bool> Toggled;
    /// <summary>One was chosen by a press.</summary>
    public event Action<PlayerOut> Picked;
    public bool Open => list.style.display == DisplayStyle.Flex;

    public PlayerPick(string title, List<PlayerOut> players, Reading reading, string chosen = null)
    {
        this.players = players;
        this.reading = reading;
        AddToClassList("player-pick");
        Add(Kit.Text(title, "player-pick-title"));
        head = new Button(() => Show(!Open)) { name = "player-pick-" + title.ToLowerInvariant() };
        head.AddToClassList("player-card");
        head.AddToClassList("player-pick-head");
        Add(head);
        list.AddToClassList("player-pick-list");
        list.style.display = DisplayStyle.None;
        Add(list);
        foreach (var p in players)
        {
            var player = p;
            var row = new Button(() =>
            {
                Choose(player);
                Picked?.Invoke(player);
            });
            row.AddToClassList("player-card");
            var card = new Card(row, player);
            cards.Add((player, card));
            list.Add(row);
        }
        Choose(players.FirstOrDefault(p => p.Id == chosen));
    }

    public void Show(bool open)
    {
        if (open == Open) return;
        list.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
        head.EnableInClassList("open", open);
        Refresh();
        Toggled?.Invoke(open);
    }

    void Choose(PlayerOut player)
    {
        Chosen = player;
        head.Clear();
        chosenCard = player == null ? null : new Card(head, player);
        if (player == null) head.Add(Kit.Text(players.Count > 0 ? "Choose a Player" : "Nobody", "player-pick-none"));
        foreach (var (p, card) in cards) card.Row.EnableInClassList("chosen", p == player);
        bool was = Open;
        Show(false);
        if (!was) Refresh();
    }

    /// <summary>The Stamina and the Condition as they are now, on the cards seen.</summary>
    public void Refresh()
    {
        if (chosenCard != null) chosenCard.Read(reading(Chosen));
        if (!Open) return;
        foreach (var (player, card) in cards) card.Read(reading(player));
    }

    /// <summary>A Player on one line for the Tactics' list (P11 todo 2.33a): its number, name, position, Score and Condition; no
    /// Stamina, which means nothing before a Match.</summary>
    public static VisualElement Line(PlayerOut player)
    {
        float condition = Mathf.Clamp01((float)Fmt.Billionths(player.Condition));
        var name = Kit.Text($"{player.FirstName} {player.LastName}", "player-card-name");
        name.enableRichText = false;
        var level = SportsUI.Group("condition-level");
        level.style.width = Length.Percent(condition * 100f);
        var line = SportsUI.Group("player-option", Kit.Text(player.ShirtNumber?.ToString() ?? "–", "player-card-number"), name,
            Kit.Position(player.RoleId, "player-option-role"), Kit.Text($"{player.TotalScore}", "player-option-score"),
            SportsUI.Group("player-card-track", level), Kit.Text(Fmt.Condition(condition), "player-card-value"));
        line.Query().ForEach(e => e.pickingMode = PickingMode.Ignore);
        return line;
    }

    sealed class Card
    {
        public readonly VisualElement Row;
        readonly VisualElement[] meters = new VisualElement[2];
        readonly Label[] values = new Label[2];

        public Card(VisualElement row, PlayerOut player)
        {
            Row = row;
            row.Add(Kit.Text(player.ShirtNumber?.ToString() ?? "–", "player-card-number"));
            var name = Kit.Text($"{player.FirstName} {player.LastName}", "player-card-name");
            name.enableRichText = false;
            row.Add(SportsUI.Group("player-card-who", name, Kit.Position(player.RoleId, "player-card-role")));
            row.Add(SportsUI.Group("player-card-readings", Line(0, "Stamina", "endurance"), Line(1, "Condition", "condition-level")));
            foreach (var child in row.Children()) child.pickingMode = PickingMode.Ignore;
        }

        VisualElement Line(int n, string what, string level)
        {
            meters[n] = SportsUI.Group(level);
            values[n] = Kit.Text("–", "player-card-value");
            return SportsUI.Group("player-card-line", Kit.Text(what, "player-card-label"),
                SportsUI.Group("player-card-track", meters[n]), values[n]);
        }

        public void Read((float? stamina, float? condition) now)
        {
            Set(0, now.stamina);
            Set(1, now.condition);
        }

        void Set(int n, float? share)
        {
            string text = share.HasValue ? Fmt.Pct(Mathf.Clamp01(share.Value)) : "–";
            if (values[n].text == text && meters[n].style.width.keyword == StyleKeyword.Undefined) return;
            values[n].text = text;
            meters[n].style.width = Length.Percent(Mathf.Clamp01(share ?? 0f) * 100f);
        }
    }
}
