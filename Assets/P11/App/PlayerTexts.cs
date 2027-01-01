// Player instructions on the profile and in live match commands (ADR-0435, ADR-0473).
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
    public const string Note = "An external AI service may process these instructions. Leave out personal details.";

    /// <summary>How long a text counts, in words, in the order offered.</summary>
    public static readonly (TextLasts lasts, string words)[] Lengths =
    {
        (TextLasts.Short, "1 minute"), (TextLasts.Mid, "2 minutes"), (TextLasts.Long, "4 minutes"),
        (TextLasts.Half, "This half"), (TextLasts.Match, "This Match"), (TextLasts.Permanent, "Permanent"),
    };

    public static TextField Field()
    {
        var f = Kit.Field("Instructions");
        f.name = "player-text";
        f.multiline = true;
        f.maxLength = Longest;
        f.AddToClassList("player-text");
        return f;
    }

    static Label Warning() => Kit.Text(Note, "player-text-note");

    public static void Edit(P11Rest api, PlayerOut player, Action saved = null)
    {
        if (AppDialog.Host != null) new InstructionsDialog(api, player, saved).Open();
    }

    sealed class InstructionsDialog : AppDialog
    {
        readonly P11Rest api;
        readonly PlayerOut player;
        readonly VisualElement actions;
        readonly Label error = Kit.InputError();
        bool saving;

        readonly Action onSaved;

        public InstructionsDialog(P11Rest api, PlayerOut player, Action saved)
        {
            this.api = api;
            this.player = player;
            onSaved = saved;
            var head = SportsUI.Group("dialog-head", Kit.Text("Player instructions", "dialog-title"),
                P11Icons.Action(P11Icons.Close, "Close dialog", Back, "dialog-close"));
            var body = Kit.Scroll();
            body.AddToClassList("dialog-body");
            Kit.KeepInputVisible(body);
            var name = Kit.Text($"{player.FirstName} {player.LastName}".Trim(), "player-name");
            name.enableRichText = false;
            body.Add(SportsUI.Group("instruction-player", Kit.Position(player.RoleId), name,
                ManagerGuide.Instructions.Icon()));
            actions = SportsUI.Group("dialog-actions", Kit.Button("Cancel", Back, outline: true));
            body.Add(new Loaded<string>(Read, Editor, "Loading instructions…", "Couldn’t load instructions."));
            var box = SportsUI.Group("dialog", head, body, error, actions);
            box.AddToClassList("instruction-dialog");
            P11Motion.Enter(box);
            Add(box);
            RegisterCallback<ClickEvent>(e => { if (e.target == this) Back(); });
        }

        public void Open() => Present();
        public override void Back() { if (!saving) Dismiss(); }

        async Task<string> Read()
        {
            var texts = await api.TeamTexts(player.TeamId) as JObject;
            var saved = texts?[player.Id];
            if (texts == null || (saved != null && saved.Type != JTokenType.String))
                throw new InvalidOperationException("Couldn’t read this player’s instructions.");
            return (string)saved ?? "";
        }

        VisualElement Editor(string saved)
        {
            var keeper = player.RoleId == "goalkeeper";
            var text = Field();
            text.label = "What should this player do?";
            text.textEdition.placeholder = keeper ? "e.g. On crosses, come out and claim the ball."
                : "e.g. When we lose the ball, press the nearest opponent.";
            text.textSelection.selectAllOnFocus = false;
            text.SetValueWithoutNotify(saved);
            var count = Kit.Text("", "instruction-count");
            var situations = SportsUI.Group("chips");
            // Each shortcut starts an editable line in the same plain text used by live commands.
            foreach (var situation in keeper
                ? new[] { "On crosses", "On goal kicks", "One-on-one" }
                : new[] { "On the ball", "Off the ball", "After a turnover" })
            {
                var chip = new Button(() =>
                {
                    text.value = text.value.TrimEnd() + Prefix(situation);
                    text.Focus();
                    text.SelectRange(text.value.Length, text.value.Length);
                }) { text = situation };
                chip.AddToClassList("chip");
                situations.Add(chip);
            }
            string Prefix(string situation) => (string.IsNullOrWhiteSpace(text.value) ? "" : "\n") + situation + ", ";
            var prompts = SportsUI.Group("instruction-prompts",
                Kit.Text("Pick a situation or write your own.", "muted"), situations);
            var editor = SportsUI.Split(prompts, SportsUI.Group("instruction-input", text, count), share: 42, breakpoint: 560);
            editor.AddToClassList("instruction-editor");
            var save = Kit.Busy("Save", async () =>
            {
                saving = true;
                editor.SetEnabled(false);
                Kit.Feedback(error, null);
                try
                {
                    bool remove = string.IsNullOrWhiteSpace(text.value);
                    await api.SetPlayerText(player.Id, new TextIn { Text = text.value });
                    AppAnalytics.For(api)?.Track(remove ? "Jev:InstructionsRemoved" : "Jev:InstructionsSaved");
                    if (api.Lifetime.IsCancellationRequested || panel == null) return;
                    if (!remove) onSaved?.Invoke();
                    Notices.Add(string.IsNullOrWhiteSpace(text.value) ? "Instructions removed" : "Instructions saved");
                    Dismiss();
                }
                catch (Exception)
                {
                    if (!api.Lifetime.IsCancellationRequested)
                        Kit.Feedback(error, "Couldn’t save instructions. Try again.");
                }
                finally
                {
                    saving = false;
                    editor.SetEnabled(true);
                }
            });
            actions.Add(save);
            void Update()
            {
                count.text = $"{text.value.Length} / {Longest}";
                save.SetEnabled(text.value != saved && (saved.Length > 0 || !string.IsNullOrWhiteSpace(text.value)));
                int used = text.value.TrimEnd().Length;
                foreach (var chip in situations.Children().OfType<Button>())
                    chip.SetEnabled(used + Prefix(chip.text).Length < Longest);
            }
            text.RegisterValueChangedCallback(_ => Update());
            Update();
            return SportsUI.Group("instruction-form", editor, Warning());
        }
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
            Add(SportsUI.Group("guide-line", Kit.Text("Player instructions", "commands-title"), ManagerGuide.LiveText.Icon()));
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
                if (Player.Chosen == null) { Notices.Add("Choose a player first.", error: true); return; }
                await send(new PlayerText { PlayerId = Player.Chosen.Id, Text = text.value ?? "", Lasts = Lengths[Math.Max(0, lasts.index)].lasts });
            }));
        }
    }
}
