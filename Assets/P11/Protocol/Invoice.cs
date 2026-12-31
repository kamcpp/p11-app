// A payment's sums (P11 todo 1.5.65): its total, what the Club's balance and the Wallet pay, whether they hold it.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace P11.Protocol
{
    public static class Invoice
    {
        /// <summary>Only a nonnegative JSON integer within Int64 range is a Token price.</summary>
        public static long? ReadPrice(JToken value) =>
            value?.Type == JTokenType.Integer && long.TryParse(value.ToString(), out long amount) && amount >= 0
                ? amount : (long?)null;

        /// <summary>The total of an invoice's items.</summary>
        public static long Total(IEnumerable<(string words, long tokens)> items) => items.Sum(i => i.tokens);

        /// <summary>What the Club's balance pays and what the Wallet pays: the Club all it can, the Wallet the rest
        /// (what the Club lacks moved from it before paying); with no Club paying, the Wallet all.</summary>
        public static (long club, long wallet) Split(long total, bool byClub, long clubHas) =>
            byClub ? (Math.Min(total, Math.Max(0, clubHas)), total - Math.Min(total, Math.Max(0, clubHas))) : (0, total);

        /// <summary>Whether the Wallet holds its part.</summary>
        public static bool Affordable(long walletPart, long walletHas) => walletPart <= walletHas;
    }
}
