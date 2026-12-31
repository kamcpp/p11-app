// The text a User writes for a Player, which only Jev reads (P11 ADR-0435, todo 2.9b): the permanent one on the Player's page, and in
// a Match's Commands one for as long as chosen (P11 ADR-0473).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using P11.Protocol;
using P11.Protocol.Rest;
using UnityEngine.UIElements;

public static class PlayerTexts
{
    public const int Longest = 200;
    public const string Note = "Only Jev reads this, in Matches where it plays your Team. Jev is an outside service: write nothing personal.";

    /// <summary>How long a text counts, in words, in the order offered.</summary>
    public static readonly (TextLasts lasts, string words)[] Lengths =
    {
        (TextLasts.Short, "1 minute"), (TextLasts.Mid, "2 minutes"), (TextLasts.Long, "4 minutes"),
        (TextLasts.Half, "This half"), (TextLasts.Match, "This Match"), (TextLasts.Permanent, "Permanent"),
    };

    public static TextField Field()
    {
        var f = Kit.Field("Text");
        f.name = "player-text";
        f.multiline = true;
        f.maxLength = Longest;
        f.AddToClassList("player-text");
        return f;
    }

    static Label Warning() => Kit.Text(Note, "player-text-note");

    /// <summary>The permanent text of an own Player, on its page.</summary>
    public static VisualElement Permanent(P11Rest api, string playerId, string teamId)
    {
        var part = new VisualElement();
        part.Add(Kit.Heading("Text for Jev"));
        var body = new VisualElement();
        part.Add(body);
        async void Load()
        {
            body.Clear();
            body.Add(Kit.Wait());
            JObject texts;
            try
            {
                texts = await api.TeamTexts(teamId) as JObject
                    ?? throw new InvalidOperationException("Couldn’t read this team’s instructions.");
            }
            catch (Exception e)
            {
                // never an empty field over a text that could not be read
                body.Clear();
                body.Add(Kit.Text(e is ApiException a ? a.Message : e.Message, "error"));
                body.Add(Kit.Link("Try again", Load));
                return;
            }
            body.Clear();
            var text = Field();
            text.SetValueWithoutNotify((string)texts?[playerId] ?? "");
            body.Add(text);
            body.Add(Warning());
            body.Add(Kit.Row(Kit.Busy("Save", () => Act.Run(api, () => api.SetPlayerText(playerId, new TextIn { Text = text.value ?? "" }),
                string.IsNullOrWhiteSpace(text.value) ? "Text removed" : "Text saved"))));
        }
        Load();
        return part;
    }

    /// <summary>In a Match's Commands: a Player of the squad, its text and how long it counts.</summary>
    public sealed class InMatch : VisualElement
    {
        public readonly PlayerPick Player;
        readonly TextField text = Field();
        readonly DropdownField lasts = new DropdownField("How long it counts", Lengths.Select(l => l.words).ToList(), 0) { name = "text-lasts" };

        /// <summary>`now`: the texts that count now.</summary>
        public InMatch(List<PlayerOut> squad, PlayerPick.Reading reading, Func<List<PlayerText>> now, Func<PlayerText, Task> send)
        {
            AddToClassList("player-texts");
            Add(Kit.Text("Text for Jev", "commands-title"));
            Player = new PlayerPick("Player", squad, reading);
            Player.Picked += p =>
            {
                var counts = now()?.Find(t => t.PlayerId == p.Id);
                text.SetValueWithoutNotify(counts?.Text ?? "");
                lasts.index = Math.Max(0, Array.FindIndex(Lengths, l => l.lasts == counts?.Lasts));
            };
            Add(Player);
            Add(text);
            lasts.AddToClassList("form-field");
            Add(lasts);
            Add(Warning());
            Add(Kit.Busy("Send", async () =>
            {
                if (Player.Chosen == null) { Notices.Add("Choose the Player the text is for.", error: true); return; }
                await send(new PlayerText { PlayerId = Player.Chosen.Id, Text = text.value ?? "", Lasts = Lengths[Math.Max(0, lasts.index)].lasts });
            }));
        }
    }
}
