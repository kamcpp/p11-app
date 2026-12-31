using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

/// <summary>One team's in-memory selection. The app drops these objects on sign-out.</summary>
public sealed class TacticsDraft
{
    JObject baseline, latest;
    Dictionary<long, string> originalSlots;
    internal JObject Options { get; private set; }
    internal readonly Dictionary<long, string> Slots = new();
    internal readonly PagePosition Position = new();
    internal string SavedFormation => (string)baseline?["formation_id"] ?? "4-4-2";
    internal bool ChangedSlot(long slot) =>
        Slots.GetValueOrDefault(slot) != originalSlots.GetValueOrDefault(slot);
    internal bool Saving { get; private set; }
    internal bool Conflict => !JToken.DeepEquals(baseline, latest);
    internal bool Dirty => baseline != null && (!JToken.DeepEquals(Options, baseline) || Slots.Count != originalSlots.Count ||
        Slots.Any(pair => !originalSlots.TryGetValue(pair.Key, out var previous) || previous != pair.Value));
    internal event Action Changed;

    internal void Read(JToken tactics)
    {
        if (Saving) return;
        latest = tactics is JObject data ? (JObject)data.DeepClone() : new JObject();
        if (baseline == null || !Dirty) Reset();
    }

    internal void Reset()
    {
        baseline = latest;
        Options = (JObject)baseline.DeepClone();
        Slots.Clear();
        foreach (var assignment in baseline["players"] as JArray ?? new JArray())
            if (assignment["slot"] != null && assignment["player_id"] != null)
                Slots[(long)assignment["slot"]] = (string)assignment["player_id"];
        originalSlots = new Dictionary<long, string>(Slots);
    }

    internal JObject Payload(JArray layout)
    {
        var result = (JObject)Options.DeepClone();
        var assignments = new JArray();
        var previous = Options["players"] as JArray;
        foreach (var position in layout)
        {
            long slot = (long)position["slot"];
            if (!Slots.TryGetValue(slot, out var id)) continue;
            // Keep each player's existing instructions when only a team option or formation changes.
            var old = previous?.FirstOrDefault(p => (string)p["player_id"] == id);
            var row = old == null ? new JObject() : (JObject)old.DeepClone();
            row["slot"] = slot;
            row["player_id"] = id;
            row["role_id"] = position["role_id"];
            row["instruction_id"] ??= "";
            row["mark_player_id"] ??= "";
            assignments.Add(row);
        }
        result["players"] = assignments;
        return result;
    }

    internal void BeginSave()
    {
        Saving = true;
        Changed?.Invoke();
    }

    internal void EndSave(JObject accepted)
    {
        if (accepted != null)
        {
            latest = accepted;
            Reset();
        }
        Saving = false;
        Changed?.Invoke();
    }
}
