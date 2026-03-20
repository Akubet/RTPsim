using RTPsim.Core;
using RTPsim.Core.ReelConfig;

// 2. Paylines — 3 примера из 20 (остальные на GitHub)
var payLines = new PayLine[]
{
    // ── Straight rows (3) ──────────────────────────────────────────
    new([(1,0),(1,1),(1,2),(1,3),(1,4)]),  // 1. Middle row
    new([(0,0),(0,1),(0,2),(0,3),(0,4)]),  // 2. Top row
    new([(2,0),(2,1),(2,2),(2,3),(2,4)]),  // 3. Bottom row

    // ── V-shapes (2) ───────────────────────────────────────────────
    new([(0,0),(1,1),(2,2),(1,3),(0,4)]),  // 4. V down
    new([(2,0),(1,1),(0,2),(1,3),(2,4)]),  // 5. V up

    // ── Diagonals (2) ──────────────────────────────────────────────
    new([(0,0),(0,1),(1,2),(2,3),(2,4)]),  // 6. Diagonal down-right
    new([(2,0),(2,1),(1,2),(0,3),(0,4)]),  // 7. Diagonal up-right

    // ── Zigzags top-heavy (4) ──────────────────────────────────────
    new([(0,0),(1,1),(0,2),(1,3),(0,4)]),  // 8.  Top zigzag
    new([(2,0),(1,1),(2,2),(1,3),(2,4)]),  // 9.  Bottom zigzag
    new([(0,0),(0,1),(1,2),(0,3),(0,4)]),  // 10. Top with mid dip
    new([(2,0),(2,1),(1,2),(2,3),(2,4)]),  // 11. Bottom with mid rise

    // ── W / M shapes (4) ───────────────────────────────────────────
    new([(1,0),(0,1),(1,2),(0,3),(1,4)]),  // 12. Mid-top zigzag
    new([(1,0),(2,1),(1,2),(2,3),(1,4)]),  // 13. Mid-bottom zigzag
    new([(0,0),(1,1),(2,2),(1,3),(2,4)]),  // 14. Down-up-down
    new([(2,0),(1,1),(0,2),(1,3),(0,4)]),  // 15. Up-down-up

    // ── Staircases (4) ─────────────────────────────────────────────
    new([(0,0),(0,1),(0,2),(1,3),(2,4)]),  // 16. Top then drop
    new([(2,0),(2,1),(2,2),(1,3),(0,4)]),  // 17. Bottom then rise
    new([(0,0),(1,1),(1,2),(1,3),(2,4)]),  // 18. Drop to mid to bottom
    new([(2,0),(1,1),(1,2),(1,3),(0,4)]),  // 19. Rise to mid to top

    // ── Cross-center (1) ───────────────────────────────────────────
    new([(0,0),(2,1),(0,2),(2,3),(0,4)]),  // 20. Full zigzag top
};

// 1. Reel strips — symbol arrays (each index = one stop position)

var weightedReels = new WeightedSymbol[][]
{
    // Reel 1 — Wild 3 = 8.3%
    [
        new(Symbol.Diamond,  2),
        new(Symbol.Ruby,     3),
        new(Symbol.Emerald,  3),
        new(Symbol.Gold,     4),
        new(Symbol.Silver,   3),
        new(Symbol.Ace,      4),
        new(Symbol.King,     4),
        new(Symbol.Queen,    4),
        new(Symbol.Jack,     5),
        new(Symbol.Wild,     2),  // середина между 2 и 4
        new(Symbol.Scatter,  2),
    ],
    // Reel 2 — Wild 3 = 8.3%
    [
        new(Symbol.Diamond,  2),
        new(Symbol.Ruby,     3),
        new(Symbol.Emerald,  2),
        new(Symbol.Gold,     3),
        new(Symbol.Silver,   3),
        new(Symbol.Ace,      4),
        new(Symbol.King,     4),
        new(Symbol.Queen,    5),
        new(Symbol.Jack,     5),
        new(Symbol.Wild,     3),
        new(Symbol.Scatter,  2),
    ],
    // Reel 3 — Wild 4 = 10.5%
    [
        new(Symbol.Diamond,  2),
        new(Symbol.Ruby,     3),
        new(Symbol.Emerald,  2),
        new(Symbol.Gold,     3),
        new(Symbol.Silver,   3),
        new(Symbol.Ace,      4),
        new(Symbol.King,     4),
        new(Symbol.Queen,    5),
        new(Symbol.Jack,     5),
        new(Symbol.Wild,     3),  // середина между 3 и 5
        new(Symbol.Scatter,  2),
    ],
    // Reel 4 — Wild 3 = 8.3%
    [
        new(Symbol.Diamond,  2),
        new(Symbol.Ruby,     3),
        new(Symbol.Emerald,  2),
        new(Symbol.Gold,     3),
        new(Symbol.Silver,   3),
        new(Symbol.Ace,      4),
        new(Symbol.King,     4),
        new(Symbol.Queen,    5),
        new(Symbol.Jack,     5),
        new(Symbol.Wild,     2),
        new(Symbol.Scatter,  2),
    ],
    // Reel 5 — Wild 2 = 5.9% (оставляем минимум для напряжения)
    [
        new(Symbol.Diamond,  2),
        new(Symbol.Ruby,     3),
        new(Symbol.Emerald,  2),
        new(Symbol.Gold,     3),
        new(Symbol.Silver,   3),
        new(Symbol.Ace,      4),
        new(Symbol.King,     4),
        new(Symbol.Queen,    5),
        new(Symbol.Jack,     5),
        new(Symbol.Wild,     2),
        new(Symbol.Scatter,  2),
    ],
};

// 3. Pay table
var payTable = new PayTable(new()
{
    [Symbol.Diamond] = new() { [3] = 80m, [4] = 300m, [5] = 1000m },
    [Symbol.Ruby] = new() { [3] = 40m, [4] = 150m, [5] = 500m },
    [Symbol.Emerald] = new() { [3] = 25m, [4] = 100m, [5] = 300m },
    [Symbol.Gold] = new() { [3] = 15m, [4] = 50m, [5] = 150m },
    [Symbol.Silver] = new() { [3] = 10m, [4] = 35m, [5] = 100m },
    [Symbol.Ace] = new() { [3] = 6m, [4] = 18m, [5] = 60m },
    [Symbol.King] = new() { [3] = 6m, [4] = 18m, [5] = 60m },
    [Symbol.Queen] = new() { [3] = 4m, [4] = 12m, [5] = 40m },
    [Symbol.Jack] = new() { [3] = 4m, [4] = 12m, [5] = 40m },
    [Symbol.Wild] = new() { [5] = 200m },
});

// 4. Assemble config
var config = new GameConfig(weightedReels, payLines, payTable);

// 5. Run
var result = new ParSheetCalculator(config).CalculateFull();