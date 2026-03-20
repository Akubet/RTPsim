using System;
using System.Collections.Generic;
using System.Text;

namespace RTPsim.Core.ReelConfig
{
    public record WeightedSymbol(Symbol Symbol, int Weight);

    public record GameConfig(WeightedSymbol[][] WeightedReels, PayLine[] PayLines, PayTable PayTable, decimal MaxWin = 5000m);
    public record ParSheetResult(decimal RTP, decimal HitFrequency, decimal Variance);

    public enum Symbol
    {
        Wild,
        Scatter,
        Diamond,
        Ruby,
        Emerald,
        Gold,
        Silver,
        Ace,
        King,
        Queen,
        Jack
    }
}
