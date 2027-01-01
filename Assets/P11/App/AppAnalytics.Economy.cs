using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using P11.Protocol.Rest;
using UnityEngine;

internal sealed partial class AppAnalytics
{
    // Local to the consenting account. No ledger keys or checkout IDs leave the device.
    string Cursor => preference + ".ledger";
    string Pending => preference + ".pending";
    string Paid => preference + ".paid";
    float nextLedger;
    int generation;
    bool reading;
    readonly HashSet<string> openOffers = new();

    internal void RefreshLedger() => nextLedger = 0;

    void ResetEconomy()
    {
        generation++;
        reading = false;
        nextLedger = 0;
        openOffers.Clear();
    }

    void ClearEconomy()
    {
        PlayerPrefs.DeleteKey(Cursor);
        PlayerPrefs.DeleteKey(Pending);
        PlayerPrefs.DeleteKey(Paid);
    }

    internal void OfferStatus(string id, string status)
    {
        if (!Active || string.IsNullOrEmpty(id)) return;
        if (status == "open") openOffers.Add(id);
        else if (status == "rejected" && openOffers.Remove(id)) Track("Market:OfferRejected");
        else if (status == "accepted") openOffers.Remove(id);
    }

    internal void Checkout(CheckoutOut checkout, long? euros)
    {
        if (!Active || checkout?.Fake != false || string.IsNullOrEmpty(checkout.CheckoutUrl)) return;
        Track("Wallet:CheckoutStarted:OneOff");
        if (string.IsNullOrEmpty(checkout.PurchaseId) || !euros.HasValue || euros <= 0 || euros > int.MaxValue / 100) return;
        string key = Hash128.Compute(checkout.PurchaseId) + "-" + euros.Value * 100;
        var pending = PlayerPrefs.GetString(Pending, "").Split(',').Where(x => x.Length > 0);
        PlayerPrefs.SetString(Pending, string.Join(",", new[] { key }.Concat(pending).Distinct().Take(32)));
        PlayerPrefs.Save();
    }

    void Investment(JObject detail)
    {
        var id = detail?["purchase_id"];
        var cents = detail?["amount_cents"];
        if (id?.Type != JTokenType.String || cents?.Type != JTokenType.Integer ||
            !int.TryParse(cents.ToString(), out int amount) || amount <= 0) return;
        var pending = PlayerPrefs.GetString(Pending, "").Split(',').ToList();
        if (!pending.Remove(Hash128.Compute(id.ToString()) + "-" + amount)) return;
        PlayerPrefs.SetString(Pending, string.Join(",", pending));
        bool repeat = PlayerPrefs.HasKey(Paid);
        PlayerPrefs.SetInt(Paid, 1);
        Submit(() => sdk.Purchase(amount));
        Track(repeat ? "Wallet:Purchase:Repeat" : "Wallet:Purchase:First");
    }

    // Poll only while opted in. Drop late responses after logout, withdrawal or a session change.
    async void BeginEconomy()
    {
        if (reading || api == null || !Active) return;
        int request = generation;
        reading = true;
        try
        {
            var client = api;
            var cursor = PlayerPrefs.GetString(Cursor, "");
            var rows = new List<LedgerEntry>();
            int size = cursor.Length == 0 ? 1 : 25;
            for (int page = 0; page < 10; page++)
            {
                var batch = await client.LedgerEntries(limit: size, offset: page * size);
                if (request != generation || !Active || batch == null) return;
                rows.AddRange(batch);
                if (cursor.Length == 0 || batch.Count < size || batch.Any(e => LedgerKey(e) == cursor)) break;
            }
            ObserveLedger(rows);
        }
        catch (Exception) { /* Analytics must not interrupt Wallet operations. Retry on the next poll. */ }
        finally
        {
            if (request == generation)
            {
                nextLedger = Time.realtimeSinceStartup + 60;
                reading = false;
            }
        }
    }

    static string LedgerKey(LedgerEntry entry) =>
        string.IsNullOrEmpty(entry?.Id) ? null : Hash128.Compute(entry.Id).ToString();

    internal void ObserveLedger(List<LedgerEntry> newestFirst)
    {
        if (!Active || newestFirst == null || newestFirst.Any(e => string.IsNullOrEmpty(e?.Id))) return;
        string cursor = PlayerPrefs.GetString(Cursor, "");
        string head = newestFirst.Count == 0 ? "empty" : LedgerKey(newestFirst[0]);
        if (head == cursor) return;
        // First read establishes a baseline. Never replay history if a cursor cannot be located.
        int count = cursor == "empty" ? newestFirst.Count : newestFirst.FindIndex(e => LedgerKey(e) == cursor);
        var seen = new HashSet<string>();
        for (int i = count - 1; i >= 0; --i)
            if (seen.Add(newestFirst[i].Id)) Movement(newestFirst[i]);
        PlayerPrefs.SetString(Cursor, head);
        PlayerPrefs.Save();
    }

    void Movement(LedgerEntry row)
    {
        long delta = (row.BoughtDelta ?? 0) + (row.EarnedDelta ?? 0);
        if (delta == 0) return;
        if (row.Reason == "transfer")
        {
            // The debit and credit represent the same transfer, never a new source or sink.
            if (delta > 0) Track(row.ClubId == null ? "Tokens:ToWallet" : "Tokens:ToClub", delta);
            return;
        }
        var detail = row.Detail as JObject;
        string category = row.Reason switch
        {
            "initial_credit" => "Initial",
            "bonus" => "Bonus",
            "investment" => "Investment",
            "reversal" => "Reversal",
            "refund" => "Refund",
            "sale" => delta > 0 ? "PlayerSold" : "PlayerBought",
            "earning" when detail?["drill_id"] != null => "Training",
            "earning" => detail?["source"]?.ToString() switch
            {
                "friendly" => "Friendly", "league" => "League", "cup" => "Cup", _ => "OtherReward"
            },
            "purchase" => detail?["item"]?.ToString() switch
            {
                "club" => "Club", "team" => "Team", "signing" => "Signing",
                "friendly" or "extra_friendly" => "Friendly",
                "cup_fee_1" or "cup_fee_2" or "cup_fee_3" or "cup_fee_4" => "Cup",
                _ => "OtherPurchase"
            },
            _ => "Other"
        };
        Submit(() => sdk.Resource(delta > 0, category, Math.Abs((float)delta)));
        if (category == "Training" && delta > 0) Track("Training:RewardReceived", delta);
        if (category == "Investment" && delta > 0 && row.ClubId == null) Investment(detail);
    }
}
