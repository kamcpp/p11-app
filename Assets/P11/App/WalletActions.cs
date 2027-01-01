using System;
using System.Collections.Generic;
using System.Linq;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Review the exact amount, frequency and destination before making a Wallet request.</summary>
static class WalletActions
{
    // The prices response exposes the monthly ceiling, not the account's unused allowance.
    static VisualElement Preview(PricesOut prices, long euros)
    {
        var title = Kit.Text("Token estimate unavailable.", "player-name");
        var card = SportsUI.Group("investment-preview", title);
        if (prices?.TokensPerEur is not long rate || rate <= 0 || euros <= 0 || euros > long.MaxValue / rate) return card;
        long tokens = euros * rate;
        title.text = $"{Fmt.Tokens(tokens)} base";
        var tiers = prices.BonusLadder;
        // The service supplies percentages derived from whole basis points.
        bool Valid(BonusTier tier) => tier?.FromEur >= 0 && tier.BonusPercent is double ratePercent &&
            ratePercent >= 0 && ratePercent <= long.MaxValue / 100;
        if (tiers == null || !tiers.All(Valid))
        {
            card.Add(Kit.Text("Bonus estimate unavailable.", "muted"));
            return card;
        }
        var tier = tiers.Where(t => t.FromEur <= euros).OrderBy(t => t.FromEur).LastOrDefault();
        decimal percentRate = (decimal)(tier?.BonusPercent ?? 0);
        if (percentRate <= 0)
        {
            card.Add(Kit.Text("No bonus at this amount.", "muted"));
            return card;
        }
        if (prices.BonusCapTokensMonth is not long cap || cap < 0 || percentRate > decimal.MaxValue / tokens)
        {
            card.Add(Kit.Text("Bonus estimate unavailable.", "muted"));
            return card;
        }
        long bonus = (long)Math.Min(cap, decimal.Floor(tokens * percentRate / 100m));
        if (bonus > long.MaxValue - tokens) return card;
        title.text = $"Up to {Fmt.Tokens(tokens + bonus)}";
        card.Add(Kit.Text($"{Fmt.Tokens(tokens)} base · Up to {Fmt.Tokens(bonus)} bonus\nBonus depends on your remaining monthly allowance.", "muted"));
        return card;
    }

    internal static void Investment(VisualElement panel, P11Rest api, PlanOut plan, PricesOut prices, Action reload)
    {
        bool monthly = plan != null && plan.Status != "canceled";
        var euros = Kit.Field("Euros", "20", number: true);
        euros.name = "euros";
        var error = Kit.InputError();
        var once = Kit.Button("Invest", null);
        var repeat = Kit.Button("Set as monthly", null, outline: true);
        var preview = new VisualElement();
        repeat.clicked += () => Review(true);
        once.clicked += () => Review(false);
        panel.Add(Kit.FieldRow(euros, once));
        panel.Add(error);
        panel.Add(preview);
        if (!monthly)
        {
            panel.Add(Kit.Text("No monthly investment.", "plan-status"));
            panel.Add(SportsUI.Group("plan-actions", repeat));
        }
        long? Amount() => prices?.MinPurchaseEur is long min && prices.MaxPurchaseEur is long max && min > 0 && max >= min
            ? Kit.Whole(euros.value, min, max) : null;

        void Validate()
        {
            var amount = Amount();
            bool valid = amount != null;
            preview.Clear();
            if (amount.HasValue) preview.Add(Preview(prices, amount.Value));
            Kit.Feedback(error, valid ? null : prices?.MinPurchaseEur == null || prices.MaxPurchaseEur == null
                ? "Investment limits unavailable. Refresh the Wallet." :
                $"Enter whole euros from €{prices.MinPurchaseEur} to €{prices.MaxPurchaseEur}, using digits only.");
            once.SetEnabled(valid);
            repeat.SetEnabled(monthly || valid);
        }
        euros.RegisterValueChangedCallback(_ => Validate());
        Validate();

        async void Review(bool recurring)
        {
            if (Amount() is not long value) return;
            string title = recurring ? $"Invest €{value} every month?" : $"Invest €{value} once?";
            string detail = recurring ? "This monthly investment will repeat until you stop it." :
                "This is a one-time investment. The next step may open checkout.";
            detail = "Personal Wallet · " + detail;
            if (!await ConfirmDialog.Ask(title, detail, recurring ? "Start monthly" : "Continue", "Go back",
                summary: Preview(prices, value))) return;
            if (panel.panel == null || Amount() != value) return;
            var restore = Kit.BeginWorking(recurring ? repeat : once, "Working…");
            panel.SetEnabled(false);
            try
            {
                if (recurring)
                {
                    var p = await Act.Run(api, () => api.PlanPut(new PlanIn { AmountEur = value }));
                    if (p == null) return;
                    if (!string.IsNullOrEmpty(p.CheckoutUrl))
                        AppAnalytics.For(api)?.Track("Wallet:CheckoutStarted:Monthly");
                    else if (p.Status == "active") AppAnalytics.For(api)?.Track("Wallet:PlanSet");
                    if (p.CheckoutUrl != null) Application.OpenURL(p.CheckoutUrl);
                    Notices.Add(p.Status == "pending" ? "Monthly investment pending" : "Monthly investment set");
                    reload();
                    return;
                }
                var checkout = await Act.Run(api, () => api.Checkout(new CheckoutIn { AmountEur = value }));
                if (checkout == null) return;
                AppAnalytics.For(api)?.Checkout(checkout, value);
                if (checkout.Fake == true)
                    await Act.Run(api, () => api.FakePay(new FakePayIn { PurchaseId = checkout.PurchaseId }),
                        $"{Fmt.Tokens((checkout.Tokens ?? 0) + (checkout.BonusTokens ?? 0))} credited", reload);
                else if (checkout.CheckoutUrl != null) Application.OpenURL(checkout.CheckoutUrl);
                else Notices.Add("Checkout unavailable. Check your Wallet before trying again.", error: true);
            }
            finally { restore(); panel.SetEnabled(true); Validate(); }
        }

    }

    internal static void MonthlyPlan(VisualElement panel, P11Rest api, PlanOut plan, Action reload)
    {
        if (plan == null || plan.Status == "canceled") return;
        var repeat = Kit.Button("Stop monthly", null, outline: true);
        repeat.clicked += Stop;
        panel.Add(Kit.Text($"€{plan.AmountEur} monthly · {plan.Status}", "plan-status"));
        panel.Add(SportsUI.Group("plan-actions", repeat));
        async void Stop()
        {
            if (!await ConfirmDialog.Ask("Stop monthly investment?", $"Stop the €{plan.AmountEur} monthly plan?",
                "Stop plan", "Keep plan", destructive: true) || panel.panel == null) return;
            var restore = Kit.BeginWorking(repeat, "Stopping…");
            try
            {
                await Act.Run(api, () => api.PlanDelete(), "Monthly investment stopped", () =>
                {
                    AppAnalytics.For(api)?.Track("Wallet:SubscriptionCancelled");
                    reload();
                });
            }
            finally { restore(); }
        }
    }

    internal sealed class TransferReview
    {
        public string ClubId, Amount;
        public int Direction, Type;
    }

    internal static void Transfer(VisualElement panel, P11Rest api, WalletOut wallet, List<ClubOut> clubs,
        Action reload, TransferReview previous, Action<TransferReview> recheck)
    {
        panel.Add(Kit.Heading("Move Tokens"));
        var labels = clubs.Select(c => clubs.Count(other => other.Name == c.Name) == 1
            ? c.Name : $"{c.Name} · {Fmt.Short(c.Id)}").ToList();
        var club = new DropdownField("Club", labels, 0) { name = "transfer-club" };
        club.AddToClassList("form-field");
        if (clubs.Count > 1) panel.Add(club);
        else panel.Add(Kit.Text(labels[0], "player-name"));
        var direction = new DropdownField("Route", new List<string> { "Wallet → Club", "Club → Wallet" }, 0)
            { name = "transfer-direction" };
        var type = new DropdownField("Type", new List<string> { "Earned", "Bought" }, 0) { name = "transfer-type" };
        foreach (var choice in new[] { direction, type }) { choice.AddToClassList("form-field"); panel.Add(choice); }
        var available = Kit.Text("", "transfer-available");
        panel.Add(available);
        var amount = Kit.Field("Tokens", number: true);
        amount.name = "transfer-amount";
        amount.textEdition.placeholder = "Whole Tokens";
        panel.Add(amount);
        var error = Kit.InputError();
        panel.Add(error);
        var preview = Kit.Text("", "transfer-preview");
        preview.enableRichText = false;
        panel.Add(preview);
        var review = Kit.Button("Review transfer", null);
        review.clicked += Review;
        panel.Add(review);
        BalanceOut ClubFunds() => club.index < 0 ? null : wallet?.Clubs?.FirstOrDefault(b => b.ClubId == clubs[club.index].Id);
        long? Available()
        {
            if (club.index < 0 || direction.index < 0 || type.index < 0) return null;
            if (!WalletPage.Verified(wallet?.Wallet) || !WalletPage.Verified(ClubFunds())) return null;
            var balance = direction.index == 0 ? wallet.Wallet : ClubFunds();
            return type.index == 0 ? balance?.Earned : balance?.Bought;
        }
        string Forecast(long value)
        {
            long delta = direction.index == 0 ? value : -value;
            if (wallet?.Wallet?.Total is not long total || ClubFunds()?.Total is not long clubTotal)
                return "Final balances unavailable.";
            return $"Wallet  ·  {(decimal)total - delta:N0} Tokens\n{labels[club.index]}  ·  {(decimal)clubTotal + delta:N0} Tokens";
        }
        void Validate()
        {
            var limit = Available();
            long? value = Kit.Whole(amount.value);
            available.text = limit >= 0 ? $"{Fmt.Tokens(limit.Value)} available" : "Balance unavailable. Refresh the Wallet.";
            string issue = string.IsNullOrWhiteSpace(amount.value) ? null :
                value == null ? "Enter a positive whole number using digits only." :
                value > limit ? $"Only {Fmt.Tokens(limit.Value)} available." : null;
            Kit.Feedback(error, issue);
            bool valid = value != null && value <= limit;
            preview.style.display = valid ? DisplayStyle.Flex : DisplayStyle.None;
            preview.text = valid ? $"After transfer\n{Forecast(value.Value)}" : "";
            review.SetEnabled(valid);
        }
        panel.RegisterCallback<ChangeEvent<string>>(_ => Validate());
        if (previous != null)
        {
            int restored = clubs.FindIndex(c => c.Id == previous.ClubId);
            if (restored >= 0)
            {
                club.index = restored;
                direction.index = previous.Direction;
                type.index = previous.Type;
                amount.value = previous.Amount;
                panel.Insert(1, Kit.Text("Balances changed. Review the updated amounts before moving Tokens.", "wrap"));
                amount.schedule.Execute(() => amount.Focus());
            }
        }
        Validate();

        async void Review()
        {
            if (Kit.Whole(amount.value) is not long value || Available() is not long limit || value > limit) return;
            int index = club.index;
            bool toClub = direction.index == 0, bought = type.index == 1;
            var chosen = clubs[index];
            string from = toClub ? "Wallet" : labels[index];
            string to = toClub ? labels[index] : "Wallet";
            string kind = bought ? "bought" : "earned";
            if (!await ConfirmDialog.Ask($"Move {Fmt.Tokens(value)}?",
                $"From {from} to {to}.\n{value:N0} {kind} Tokens will move.\n\nAfter transfer\n{Forecast(value)}",
                "Move Tokens", "Go back")) return;
            if (panel.panel == null || index != club.index || toClub != (direction.index == 0) ||
                bought != (type.index == 1) || Kit.Whole(amount.value) != value) return;
            var restore = Kit.BeginWorking(review, "Checking…");
            panel.SetEnabled(false);
            WalletOut latest;
            try { latest = await api.Wallet(); }
            catch (Exception)
            {
                restore();
                panel.SetEnabled(true);
                Kit.Feedback(error, "Couldn’t check your balances. No transfer was sent. Try again.");
                return;
            }
            if (panel.panel == null || !panel.parent.enabledInHierarchy) return;
            bool Same(BalanceOut before, BalanceOut after) => WalletPage.Verified(after) &&
                before.Total == after.Total && before.Earned == after.Earned && before.Bought == after.Bought;
            if (!Same(wallet.Wallet, latest?.Wallet) ||
                !Same(ClubFunds(), latest?.Clubs?.FirstOrDefault(b => b.ClubId == chosen.Id)))
            {
                Notices.Add("Balances changed. No transfer was sent.");
                recheck(new TransferReview { ClubId = chosen.Id, Direction = direction.index, Type = type.index, Amount = amount.value });
                return;
            }
            review.text = "Moving…";
            var result = await Act.Run(api, () => api.Transfer(new TransferIn
            {
                ClubId = chosen.Id, To = toClub ? "club" : "wallet", Bought = bought ? value : 0, Earned = bought ? 0 : value
            }), $"Moved {Fmt.Tokens(value)} to {to}");
            restore();
            if (result != null) reload();
            else
            {
                // A failed response can follow a completed transfer. Ask the user to reconcile first.
                foreach (var input in new VisualElement[] { club, direction, type, amount }) input.SetEnabled(false);
                review.style.display = DisplayStyle.None;
                Kit.Feedback(error, "Check your balances and ledger before trying again.");
                panel.Add(Kit.Button("Refresh balances", reload, outline: true));
                panel.SetEnabled(true);
            }
        }
    }
}
