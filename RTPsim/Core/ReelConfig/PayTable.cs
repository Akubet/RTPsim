using System;
using System.Collections.Generic;
using System.Text;

namespace RTPsim.Core.ReelConfig
{
    // ── Pay table lookup ───────────────────────────────────────────────────────────

    public class PayTable
    {
        // [symbol][matchCount] → multiplier
        private readonly Dictionary<Symbol, Dictionary<int, decimal>> _table;

        public PayTable(Dictionary<Symbol, Dictionary<int, decimal>> table)
            => _table = table;

        public decimal GetPayout(Symbol symbol, int count)
            => _table.TryGetValue(symbol, out var counts)
               && counts.TryGetValue(count, out var payout)
                ? payout
                : 0m;
    }
}
