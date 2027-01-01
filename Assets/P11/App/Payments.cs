using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using P11.Protocol;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>How a payment is met, as the web's (kam: "when doing anything that has a payment ... a section in the
/// creation dialog"): what is bought, its price, the balance paying it (a Club's, else the Wallet), and before paying what
/// that balance lacks moved from the Wallet, always (P11 todo 1.5.65, kam: "no chekcbox, if the club has no money, we
/// always take it from user's wallet. do not change the sagaor flow, we only provide true for that option").</summary>
public sealed class Payment
{
    readonly P11Rest api;
    /// <summary>What is bought: each line's words and its Tokens (the invoice's rows).</summary>
    public readonly List<(string words, long tokens)> Items;
    public readonly string ClubId;
    public BalanceOut Club, Wallet;
    public long Transferred { get; private set; }
    public bool TransferPending { get; private set; }

    public Payment(P11Rest api, IEnumerable<(string, long)> items, string clubId = null)
    {
        this.api = api;
        Items = items.ToList();
        ClubId = clubId;
    }

    // A missing, non-integer or out-of-range price must never become a free purchase.
    public static long? PriceOf(PricesOut prices, string item)
    {
        if (string.IsNullOrWhiteSpace(item)) return null;
        return Invoice.ReadPrice((prices?.Prices as JObject)?[item]);
    }

    public static Payment Priced(P11Rest api, string words, long? price, string clubId) =>
        price is long amount && amount >= 0 ? new Payment(api, new[] { (words, amount) }, clubId) : null;

    /// <summary>The price: the invoice's total.</summary>
    public long Price => Invoice.Total(Items);

    public bool HasBalances => Wallet?.Total >= 0 && (ClubId == null || Club?.Total >= 0);

    /// <summary>What the Club pays and what the Wallet pays (all of it when no Club pays).</summary>
    public (long club, long wallet) Split => Invoice.Split(Price, ClubId != null, Club?.Total ?? 0);

    // Check both the total and the transferable portions before moving any Tokens.
    public bool Affordable => Price == 0 || (HasBalances && Invoice.Affordable(Split.wallet, Wallet.Total.Value)
        && (ClubId == null || Split.wallet == 0 || CanTransfer(Split.wallet)));

    bool CanTransfer(long amount) =>
        (Wallet.Earned ?? 0) >= 0 && (Wallet.Bought ?? 0) >= Math.Max(0, amount - (Wallet.Earned ?? 0));

    (long earned, long bought) Funding()
    {
        if (ClubId == null || !HasBalances) return (0, 0);
        long amount = Split.wallet;
        long earned = Math.Min(amount, Wallet.Earned ?? 0);
        return (earned, amount - earned);
    }

    internal string FundingNote()
    {
        if (ClubId == null || !HasBalances || Split.wallet == 0) return "";
        var (earned, bought) = Funding();
        return $"Move {Fmt.Tokens(Split.wallet)} from your Wallet to the club now ({earned:N0} earned, {bought:N0} bought).";
    }

    // A transfer funds the club immediately. A bid is only charged on seller acceptance.
    internal VisualElement Review(bool offer)
    {
        var box = SportsUI.Group("payment-review");
        void Line(string label, long amount)
        {
            box.Add(SportsUI.Group("review-line", Kit.Text(label, "review-label"),
                Kit.Text(Fmt.Tokens(amount), "review-value")));
        }
        if (offer)
        {
            Line("Move from Wallet now", Split.wallet);
            Line("Club pays if accepted", Price);
        }
        else Line(ClubId == null ? "Wallet pays now" : "Club pays now", Price);
        if (!HasBalances) return box;
        if (ClubId != null)
        {
            long funded = Club.Total.Value + Split.wallet;
            if (offer) Line("Club after transfer", funded);
            Line(offer ? "Club if accepted" : "Club after payment", funded - Price);
        }
        Line("Wallet after", Wallet.Total.Value - Split.wallet);
        return box;
    }

    public async Task Load()
    {
        Wallet = Club = null;
        var w = await api.Wallet();
        api.Lifetime.ThrowIfCancellationRequested();
        Wallet = w?.Wallet;
        Club = ClubId == null ? null : w?.Clubs?.FirstOrDefault(c => c?.ClubId == ClubId);
    }

    /// <summary>Check again after confirmation. Only transfer the full shortfall, earned first.</summary>
    public async Task<bool> Settle()
    {
        if (Price == 0) return true;
        var approved = Funding();
        var balances = (Wallet?.Total, Club?.Total);
        await Load();
        if (!Affordable) return false;
        if (approved != Funding())
            throw new InvalidOperationException("Balances changed. Review the new Wallet transfer before confirming again.");
        if (balances != (Wallet?.Total, Club?.Total))
            throw new InvalidOperationException("Balances changed. Review the updated amounts before confirming again.");
        long amount = Split.wallet;
        if (ClubId == null || amount == 0) return true;
        long earned = Math.Min(amount, Wallet.Earned ?? 0);
        long bought = amount - earned;
        TransferPending = true;
        api.Lifetime.ThrowIfCancellationRequested();
        await api.Transfer(new TransferIn { ClubId = ClubId, To = "club", Earned = earned > 0 ? earned : null, Bought = bought > 0 ? bought : null });
        Transferred += amount;
        TransferPending = false;
        await Load();
        if (!HasBalances || Club.Total < Price)
            throw new InvalidOperationException("Couldn’t verify the transfer. Check the Wallet.");
        return true;
    }
}

/// <summary>The invoice, as the web's: each item and its Tokens, the total, large, bold and lavender as on the Wallet page
/// (P11 todo 1.5.65); then the Club's balance and the User's balance, green and smaller (P11 todo 1.5.66).</summary>
public sealed class PaymentInvoice : VisualElement
{
    readonly Payment p;
    readonly VisualElement split;

    public VisualElement Total { get; }

    public PaymentInvoice(Payment payment, bool offer = false)
    {
        p = payment;
        AddToClassList("payment");
        foreach (var (words, tokens) in p.Items) Add(Row(words, tokens, "payment-number"));
        var line = new VisualElement();
        line.AddToClassList("payment-rule");
        Add(line);
        Total = Row(offer ? "Offer" : "Total", p.Price, "payment-total", "payment-total-words");
        Total.AddToClassList("invoice-total");
        split = new VisualElement();
        split.Add(Kit.Text("Reading the balances…", "muted"));
        Add(split);
    }

    static VisualElement Row(string words, long tokens, string numberClass, string wordsClass = null)
    {
        var row = new VisualElement();
        row.AddToClassList("payment-row");
        var w = Kit.Text(words, wordsClass ?? "payment-words");
        w.style.flexGrow = 1;
        row.Add(w);
        row.Add(Kit.Text(Fmt.Tokens(tokens), numberClass));
        return row;
    }

    internal void RenderBalances()
    {
        split.Clear();
        if (!p.HasBalances) return;
        if (p.ClubId != null) split.Add(Row("Club's balance", p.Club.Total.Value, "payment-balance", "muted"));
        split.Add(Row("Wallet balance", p.Wallet.Total.Value, "payment-balance", "muted"));
        if (p.Affordable && p.FundingNote() is string note && note.Length > 0)
            split.Add(Kit.Text(note, "funding-note"));
    }
}

/// <summary>A yes-or-no question over the app (P11 todo 1.5.65: a payment's Pay and Cancel each confirmed).</summary>
public sealed class ConfirmDialog : AppDialog
{
    readonly Action back;
    public override void Back() => back();

    ConfirmDialog(string question, string detail, Action<bool> answer, string accept, string decline, bool destructive, VisualElement summary)
    {
        AddToClassList("confirmation");
        EnableInClassList("destructive-confirmation", destructive);
        var box = new VisualElement();
        box.AddToClassList("dialog");
        P11Motion.Enter(box);
        box.AddToClassList("dialog-small");
        var title = Kit.Text(question, "dialog-title");
        var description = Kit.Text(detail, "muted");
        title.enableRichText = description.enableRichText = false;
        title.style.whiteSpace = WhiteSpace.Normal;
        var body = Kit.Scroll();
        body.AddToClassList("confirmation-body");
        body.Add(title);
        body.Add(description);
        if (summary != null) body.Add(summary);
        box.Add(body);
        var actions = new VisualElement();
        actions.AddToClassList("dialog-actions");
        bool answered = false;
        void Complete(bool accepted)
        {
            if (answered) return;
            answered = true;
            Dismiss();
            answer(accepted);
        }
        // Session expiry removes the entire dialog stack, including pending questions.
        RegisterCallback<DetachFromPanelEvent>(_ =>
        {
            if (answered) return;
            answered = true;
            answer(false);
        });
        back = () => Complete(false);
        actions.Add(Kit.Button(decline, back, outline: true));
        var yes = Kit.Button(accept, () => Complete(true), outline: destructive);
        yes.name = "confirm-accept";
        if (destructive) yes.AddToClassList("destructive");
        actions.Add(yes);
        box.Add(actions);
        Add(box);
    }

    /// <summary>The User's answer: yes or no.</summary>
    public static Task<bool> Ask(string question, string detail, string accept = "Yes", string decline = "No", bool destructive = false, VisualElement summary = null)
    {
        // A duplicate invocation must never share a positive answer with the original operation.
        if (Host == null || Top is ConfirmDialog) return Task.FromResult(false);
        var answered = new TaskCompletionSource<bool>();
        var dialog = new ConfirmDialog(question, detail, a => answered.TrySetResult(a), accept, decline, destructive, summary);
        dialog.Present(dialog.Q<Button>(className: "button-outline"));
        return answered.Task;
    }
}

/// <summary>Local validation points to the control that needs attention.</summary>
internal sealed class FieldError : Exception
{
    public readonly VisualElement Field;

    public FieldError(VisualElement field, string message) : base(message) => Field = field;
}

/// <summary>The payment dialog, the same for every Token payment, as the web's (P11 todo 1.5.65, kam: "1) the payment has
/// a title "Play a Bot now" 2) a table like an inovice ... 3) ... Pay Cancel buttons, clicking outside wont close the
/// dialog. 4) both Cancel and Pay must ask for confirmation. 5) This must become the theme for anywhere we have token
/// payment"): titled by what is bought, its own fields first, the invoice, its button and Cancel each confirmed; no close
/// icon, a click outside does nothing. Its button is named by what it does, the title's first word ("Create", "Sign"),
/// never "Pay" (P11 todo 2.12).</summary>
public sealed class PaymentDialog : AppDialog
{
    readonly VisualElement invoice;
    readonly VisualElement total = new VisualElement();
    readonly Label error;
    readonly Label validation = Kit.Text("", "error");
    readonly Label warning = Kit.Text("", "error");
    PaymentInvoice current;
    readonly Button pay;
    readonly Func<Task<object>> defaultAction;
    Payment payment;
    Func<Task<object>> submit;
    bool submitting;
    Payment funded;
    Action<string> trackPending;
    readonly P11Rest client;
    bool reportedShortfall;
    internal string CompletedEvent { get; set; }
    internal bool? Jev { get; set; }
    internal long QuotedPrice => payment.Price;
    internal Func<string> ReviewContext { get; set; }
    internal Func<Task<Payment>> Requote { get; set; }
    readonly Func<string> offerClub;

    string CancelDetail()
    {
        if (funded == null) return "No Tokens are spent.";
        if (funded != payment || funded.TransferPending || !funded.HasBalances || funded.Club.Total < funded.Transferred)
            return "Check your Wallet and Club balances.";
        // Distinguish the transferred amount from a pre-existing Club balance.
        if (funded.Club.Total > funded.Transferred)
            return funded.Transferred == 1 ? "1 Token was transferred to your Club." :
                $"{Fmt.Tokens(funded.Transferred)} were transferred to your Club.";
        return funded.Transferred == 1 ? "1 Token remains in your Club." :
            $"{Fmt.Tokens(funded.Transferred)} remain in your Club.";
    }

    /// <summary>Asked first, as every payment's Cancel.</summary>
    public override async void Back()
    {
        if (submitting) return;
        if (offerClub != null && funded == null) { Dismiss(); return; }
        if (await ConfirmDialog.Ask("Cancel this payment?", CancelDetail(), "Cancel payment", "Go back")) Dismiss();
    }

    PaymentDialog(string title, IEnumerable<VisualElement> fields, Payment first, Func<Task<object>> onPay, P11Rest api,
        Action onDone, Action prepare = null, Func<string> offerClub = null)
    {
        client = api;
        this.offerClub = offerClub;
        var box = new VisualElement();
        box.AddToClassList("dialog");
        P11Motion.Enter(box);
        var head = new VisualElement();
        head.AddToClassList("dialog-head");
        head.Add(Kit.Text(title, "dialog-title"));
        box.Add(head);
        var body = new ScrollView();
        body.AddToClassList("dialog-body");
        body.verticalScroller.AddToClassList("p11-scrollbar");
        box.AddToClassList("payment-dialog");
        // Use the area inside the safe insets, independent of how much the invoice contains.
        RegisterCallback<GeometryChangedEvent>(_ =>
        {
            float height = contentRect.height;
            box.EnableInClassList("compact-payment", height <= (Phone.On ? 600 : 760));
            box.EnableInClassList("short-payment", height <= 520);
        });
        // Disable the group as a unit so locked fields stay locked after a failed payment.
        // Leave the scroll view and invoice readable while the request is in flight.
        var inputs = new VisualElement();
        inputs.AddToClassList("payment-inputs");
        foreach (var field in fields ?? Enumerable.Empty<VisualElement>())
        {
            inputs.Add(field);
            if (!field.ClassListContains("form-field")) continue;
            var label = field.Children().OfType<Label>().FirstOrDefault();
            if (label == null) continue;
            label.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                // Leave a gap between a short label and the control in the 76-point column.
                float width = label.MeasureTextSize(label.text, 0, VisualElement.MeasureMode.Undefined,
                    0, VisualElement.MeasureMode.Undefined).x;
                field.EnableInClassList("inline-label", width > 0 && width <= 70);
            });
        }
        validation.AddToClassList("field-error");
        inputs.RegisterCallback<ChangeEvent<string>>(_ => ClearValidation());
        inputs.RegisterCallback<ChangeEvent<bool>>(_ => ClearValidation());
        body.Add(inputs);
        invoice = new VisualElement();
        body.Add(invoice);
        error = Kit.Text("", "error");
        error.style.display = DisplayStyle.None;
        body.Add(error);
        box.Add(body);
        box.Add(total);
        warning.AddToClassList("payment-warning");
        box.Add(warning);
        var actions = new VisualElement();
        actions.AddToClassList("dialog-actions");
        string deed = title.Split(' ')[0];
        pay = Kit.Button(offerClub == null ? deed : "Review offer", null);
        pay.name = "payment-submit";
        var cancel = Kit.Button("Cancel", Back, outline: true);
        actions.Add(cancel);

        bool Ready()
        {
            ClearValidation();
            error.style.display = DisplayStyle.None;
            try
            {
                prepare?.Invoke();
                return true;
            }
            catch (FieldError e)
            {
                validation.text = e.Message;
                inputs.Insert(inputs.IndexOf(e.Field) + 1, validation);
                validation.schedule.Execute(() =>
                {
                    body.ScrollTo(e.Field);
                    body.ScrollTo(validation);
                });
                return false;
            }
        }

        pay.clicked += async () =>
        {
            if (Top != this || !pay.enabledSelf || submitting || !Ready()) return;
            var confirmed = payment;
            var action = submit;
            bool offer = offerClub != null;
            string question = offer ? $"Offer {Fmt.Tokens(confirmed.Price)}?" : $"{title} for {Fmt.Tokens(confirmed.Price)}?";
            string context = ReviewContext?.Invoke();
            string detail = offer ? $"{title} · {confirmed.Items[0].words}\n{offerClub()} pays the seller if they accept." :
                context ?? (confirmed.ClubId == null ? "Paid from your Wallet." : "Paid by your club.");
            string transfer = confirmed.FundingNote();
            if (transfer.Length > 0) detail += "\n" + transfer;
            if (offer && confirmed.Split.wallet > 0) detail += "\nIf declined, the transfer stays in the club.";
            if (!await ConfirmDialog.Ask(question, detail, offer ? "Send offer" : deed, "Go back",
                summary: confirmed.Review(offer))) return;
            // A new selection, even at the same price, needs its own confirmation.
            // A scheduled kick-off can expire while the confirmation is open.
            if (Top != this || confirmed != payment || action != submit || submitting || !Ready() || context != ReviewContext?.Invoke()) return;
            var lifetime = api?.Lifetime ?? default;
            if (lifetime.IsCancellationRequested) return;
            submitting = true;
            var restore = Kit.BeginWorking(pay, "Working…");
            cancel.SetEnabled(false);
            inputs.SetEnabled(false);
            try
            {
                if (Requote != null)
                {
                    var fresh = await Requote() ?? throw new InvalidOperationException("Couldn’t verify the latest price. Try again shortly.");
                    if (Top != this) return;
                    if (fresh.ClubId != confirmed.ClubId || !fresh.Items.SequenceEqual(confirmed.Items))
                    {
                        Replace(fresh, action);
                        error.text = "The price changed. Review the new total and confirm again.";
                        error.style.display = DisplayStyle.Flex;
                        error.schedule.Execute(() => body.ScrollTo(error));
                        return;
                    }
                }
                if (!await confirmed.Settle() || Top != this) return;
                if (!offer) Notices.Add($"{title}: sent");
                var r = await action();
                if (lifetime.IsCancellationRequested) return;
                void Completed()
                {
                    var analytics = AppAnalytics.For(api);
                    analytics?.Track(CompletedEvent);
                    if (Jev.HasValue) analytics?.Track(Jev.Value ? "Jev:Enabled" : "Jev:Disabled");
                    onDone?.Invoke();
                }
                if (Sagas.Of(r) is string saga)
                {
                    if (trackPending != null) trackPending(saga);
                    else Sagas.Follow(api, title, saga, Completed);
                }
                else
                {
                    if (!offer) Notices.Add($"{title}: done");
                    if (r == null || r is RestAnswer { Status: 202 }) onDone?.Invoke();
                    else Completed();
                }
                Dismiss();
            }
            catch (Exception e)
            {
                if (lifetime.IsCancellationRequested) return;
                // A transfer can succeed even when the subsequent request fails.
                // Keep the original error and do not unlock retry with stale balances.
                if (confirmed.TransferPending || confirmed.Transferred > 0) funded = confirmed;
                await ReadBalances(confirmed);
                if (lifetime.IsCancellationRequested) return;
                var why = e.Message;
                Notices.Add($"{title}: {why}", error: true);
                error.text = why;
                error.style.display = DisplayStyle.Flex;
                error.schedule.Execute(() => body.ScrollTo(error));
            }
            finally
            {
                submitting = false;
                inputs.SetEnabled(true);
                cancel.SetEnabled(true);
                restore();
                if (parent != null && current != null) RenderPayment();
            }
        };
        actions.Add(pay);
        box.Add(actions);
        Add(box);
        defaultAction = onPay;
        Use(first);
        // (no close on a click outside: P11 todo 1.5.65)
    }

    internal void ClearValidation() => validation.RemoveFromHierarchy();

    // A changed team or item invalidates the displayed amount and any outstanding price read.
    internal async void Quote(Func<Task<Payment>> read)
    {
        if (submitting) return;
        Requote = read;
        Use(null);
        invoice.Clear();
        invoice.Add(Kit.Text("Checking price…", "muted"));
        Payment price;
        try { price = await read(); }
        catch (Exception) { price = null; }
        if (parent == null || Requote != read) return;
        if (price != null) Use(price);
        else
        {
            invoice.Clear();
            invoice.Add(Kit.Text("Couldn’t verify the price.", "error"));
            invoice.Add(Kit.Button("Retry price", () => Quote(read), outline: true));
        }
    }

    /// <summary>A pending price clears the old invoice. Cancel remains available until settlement.</summary>
    public void Use(Payment p, Func<Task<object>> onPay = null)
    {
        if (submitting) return;
        Replace(p, onPay);
    }

    void Replace(Payment p, Func<Task<object>> onPay = null)
    {
        ClearValidation();
        payment = p;
        submit = p == null ? null : onPay ?? defaultAction;
        pay.EnableInClassList("price-unavailable", true);
        pay.SetEnabled(false);
        warning.style.display = DisplayStyle.None;
        error.style.display = DisplayStyle.None;
        invoice.Clear();
        total.Clear();
        current = p == null ? null : new PaymentInvoice(p, offerClub != null);
        if (current != null)
        {
            invoice.Add(current);
            total.Add(current.Total);
            _ = LoadInvoice(current, p);
        }
        // A Cup supplies its own loading/error status until it binds an action.
        else if (defaultAction != null)
            invoice.Add(Kit.Text("Price unavailable. Refresh to try again.", "error"));
    }

    static async Task ReadBalances(Payment p)
    {
        try { await p.Load(); }
        catch (Exception) { /* Load clears the previous balances before requesting new ones. */ }
    }

    async Task LoadInvoice(PaymentInvoice view, Payment p)
    {
        await ReadBalances(p);
        // An older Club's response must never unlock the current invoice.
        if (view == current) RenderPayment();
    }

    void RenderPayment()
    {
        current.RenderBalances();
        bool affordable = payment.Affordable;
        if (!affordable)
        {
            long missing = payment.HasBalances ? payment.Split.wallet - payment.Wallet.Total.Value : 0;
            if (missing > 0 && !reportedShortfall && AppAnalytics.For(client) is AppAnalytics analytics)
            {
                reportedShortfall = true;
                analytics.Track("Tokens:Insufficient", missing);
            }
            warning.text = missing > 0
                ? $"You need {missing:#,0} more {(missing == 1 ? "Token" : "Tokens")}."
                : "Balances unavailable. Reopen to retry.";
        }
        else warning.text = "";
        warning.style.display = affordable ? DisplayStyle.None : DisplayStyle.Flex;
        pay.EnableInClassList("price-unavailable", !affordable);
        pay.SetEnabled(affordable && submit != null);
    }

    /// <summary>Validate before asking, then freeze the request before settlement starts.</summary>
    public static PaymentDialog ShowForm<T>(string title, IEnumerable<VisualElement> fields, Payment payment,
        Func<T> read, Func<T, Task<object>> send, P11Rest api, Action onDone, Func<string> offerClub = null,
        Action<string> trackPending = null)
    {
        T request = default;
        var dialog = new PaymentDialog(title, fields, payment, () => send(request), api, onDone, () => request = read(), offerClub);
        dialog.trackPending = trackPending;
        if (Host != null) dialog.Present();
        return dialog;
    }

    public static PaymentDialog Show(string title, IEnumerable<VisualElement> fields, Payment payment, Func<Task<object>> onPay, P11Rest api, Action onDone = null)
    {
        var dialog = new PaymentDialog(title, fields, payment, onPay, api, onDone);
        if (Host != null) dialog.Present();
        return dialog;
    }
}
