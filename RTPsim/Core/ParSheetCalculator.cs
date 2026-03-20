using RTPsim.Core.ReelConfig;
using System.Numerics;

namespace RTPsim.Core
{
    /// <summary>
    /// Core PAR sheet calculator.
    /// Performs exact enumeration of all reel stop combinations to compute
    /// base game RTP, Hit Frequency, and Variance — then runs Monte Carlo
    /// simulation to estimate the bonus round contribution.
    /// </summary>
    public class ParSheetCalculator
    {
        private readonly GameConfig _config;

        /// <summary>
        /// Flat symbol arrays expanded from WeightedSymbol definitions.
        /// e.g. Diamond×2 → [Diamond, Diamond]
        /// Each index corresponds to a physical stop position on the reel.
        /// </summary>
        private readonly Symbol[][] _expandedReels;

        public ParSheetCalculator(GameConfig config)
        {
            _config = config;
            _expandedReels = config.WeightedReels
                .Select(ExpandReel)
                .ToArray();
        }

        // ── Reel expansion ─────────────────────────────────────────────────────

        /// <summary>
        /// Converts a weighted symbol definition into a flat stop array.
        /// Weight controls how many physical stops a symbol occupies,
        /// which directly determines its probability of appearing.
        /// </summary>
        private static Symbol[] ExpandReel(WeightedSymbol[] reel)
            => reel.SelectMany(ws => Enumerable.Repeat(ws.Symbol, ws.Weight))
                   .ToArray();

        // ── Base game exact calculation ────────────────────────────────────────

        /// <summary>
        /// Enumerates every possible stop combination across all reels (exact).
        /// Uses Parallel.For over reel 0 stops for multi-core speedup.
        /// Each thread accumulates results locally — single lock per reel-0 stop
        /// to avoid per-spin contention overhead.
        ///
        /// Total iterations = product of all reel lengths.
        /// e.g. 5 reels × 35 stops = 52,521,875 combinations.
        /// </summary>
        public ParSheetResult Calculate()
        {
            // Total number of unique spin outcomes
            long totalCombinations = 1;
            foreach (var reel in _expandedReels)
                totalCombinations *= reel.Length;

            // Global accumulators — written only inside lock
            decimal totalWin = 0;
            decimal sumXSquared = 0;   // used to compute variance: E[X²] - (E[X])²
            long hitCount = 0;   // spins with at least one winning line
            long cappedCount = 0;   // spins where raw win exceeded MaxWin cap
            decimal cappedAmount = 0;   // total value lost to the MaxWin cap
            long processed = 0;   // combinations evaluated so far (for progress)

            int lastPercent = -1;
            var spinner = new[] { '|', '/', '-', '\\' };
            var lockObj = new object();

            // Parallelise over reel 0 — each thread owns one slice of the outcome space
            int reel0Size = _expandedReels[0].Length;

            Parallel.For(0, reel0Size, reel0Stop =>
            {
                // Thread-local accumulators — no locking inside the inner loop
                decimal localWin = 0;
                decimal localSumXSq = 0;
                long localHits = 0;
                long localCappedCount = 0;
                decimal localCappedAmt = 0;

                foreach (var stops in EnumerateStopsFrom(reel0Stop))
                {
                    var grid = BuildGrid(stops);
                    decimal rawWin = EvaluateAllLinesRaw(grid);
                    decimal cappedWin = Math.Min(rawWin, _config.MaxWin);

                    // Track how much RTP the MaxWin cap removes
                    if (rawWin > _config.MaxWin)
                    {
                        localCappedCount++;
                        localCappedAmt += rawWin - cappedWin;
                    }

                    localWin += cappedWin;
                    localSumXSq += cappedWin * cappedWin;
                    if (cappedWin > 0) localHits++;
                }

                // Merge thread-local results into global accumulators
                lock (lockObj)
                {
                    totalWin += localWin;
                    sumXSquared += localSumXSq;
                    hitCount += localHits;
                    cappedCount += localCappedCount;
                    cappedAmount += localCappedAmt;

                    // Each reel-0 stop covers (reel1.Length × ... × reel4.Length) combinations
                    processed += _expandedReels.Skip(1)
                                               .Aggregate(1L, (acc, r) => acc * r.Length);

                    // Refresh progress bar — cheap because it runs once per reel-0 stop
                    int percent = (int)(processed * 100 / totalCombinations);
                    if (percent != lastPercent)
                    {
                        lastPercent = percent;
                        char spin = spinner[(percent / 2) % 4];
                        int bar = percent / 5; // 20-char bar → each char = 5%

                        Console.SetCursorPosition(0, 0);
                        Console.Write($"{spin} Calculating PAR sheet...\n");
                        Console.Write($"  [{new string('#', bar)}{new string('.', 20 - bar)}] {percent,3}%\n");
                        Console.Write($"  Combinations : {processed:N0} / {totalCombinations:N0}\n");
                        Console.Write($"  Hits so far  : {hitCount:N0}\n");
                        Console.Write($"  RTP so far   : {totalWin / processed / _config.PayLines.Length:P2}\n");
                    }
                }
            });

            // RTP = total payout / (total outcomes × lines)
            // Dividing by lines normalises to a per-bet-unit basis
            decimal rtp = totalWin / (totalCombinations * _config.PayLines.Length);

            // Variance = E[X²] - (E[X])² — measures payout spread (volatility signature)
            decimal variance = (sumXSquared / totalCombinations / _config.PayLines.Length) - (rtp * rtp);

            // Report MaxWin cap impact — should be < 0.3% RTP loss for a well-tuned game
            Console.WriteLine($"\n── Max Win impact ─────────────────────────────────────");
            Console.WriteLine($"  Cap value       : {_config.MaxWin}x");
            Console.WriteLine($"  Spins capped    : {cappedCount:N0} " +
                              $"({cappedCount * 100m / totalCombinations:F4}%)");
            Console.WriteLine($"  RTP lost to cap : {cappedAmount / (totalCombinations * _config.PayLines.Length):P3}");
            Console.WriteLine($"────────────────────────────────────────────────────────");

            return new ParSheetResult(
                RTP: rtp,
                HitFrequency: hitCount / (decimal)totalCombinations,
                Variance: variance
            );
        }

        // ── Stop enumeration ───────────────────────────────────────────────────

        /// <summary>
        /// Yields every combination of stop positions with reel 0 fixed.
        /// Works like an odometer: rightmost reel increments first,
        /// carries left when it wraps around.
        /// Reel 0 is fixed so Parallel.For can slice the work cleanly.
        /// </summary>
        private IEnumerable<int[]> EnumerateStopsFrom(int reel0Stop)
        {
            int reelCount = _expandedReels.Length;
            var stops = new int[reelCount];
            stops[0] = reel0Stop; // reel 0 is owned by the calling thread

            while (true)
            {
                yield return (int[])stops.Clone();

                // Increment from the last reel, carry left as needed
                int reel = reelCount - 1;
                while (reel >= 1) // never touch reel 0
                {
                    stops[reel]++;
                    if (stops[reel] < _expandedReels[reel].Length) break;
                    stops[reel] = 0;
                    reel--;
                }

                if (reel < 1) yield break; // all combinations for this reel-0 stop exhausted
            }
        }

        // ── Grid construction ──────────────────────────────────────────────────

        /// <summary>
        /// Builds the 3-row visible window for a given set of stop positions.
        /// Row 0 = top, Row 1 = middle (most paylines pass through here), Row 2 = bottom.
        /// Uses modular indexing so the reel strip wraps correctly at the boundary.
        /// </summary>
        private Symbol[,] BuildGrid(int[] stops)
        {
            int rows = 3;
            int cols = _expandedReels.Length;
            var grid = new Symbol[rows, cols];

            for (int col = 0; col < cols; col++)
            {
                var strip = _expandedReels[col];
                int len = strip.Length;
                int stop = stops[col];

                for (int row = 0; row < rows; row++)
                    grid[row, col] = strip[(stop + row) % len]; // wraps at strip boundary
            }

            return grid;
        }

        // ── Line evaluation ────────────────────────────────────────────────────

        /// <summary>
        /// Sums payouts across all configured paylines without applying MaxWin cap.
        /// Raw value is used for cap accounting; capped value is used for RTP math.
        /// </summary>
        private decimal EvaluateAllLinesRaw(Symbol[,] grid)
        {
            decimal total = 0;
            foreach (var line in _config.PayLines)
                total += EvaluateLine(grid, line);
            return total;
        }

        /// <summary>
        /// Evaluates a single payline using left-to-right matching rules.
        ///
        /// Algorithm:
        ///   1. Read symbols along the payline positions.
        ///   2. Find the first non-Wild, non-Scatter symbol — this is the base symbol.
        ///   3. Count consecutive matches (base symbol OR Wild) from left.
        ///   4. Break at first mismatch — chain is over.
        ///   5. Return payout for (baseSymbol, matchCount) from pay table.
        ///
        /// Special cases:
        ///   - All Wilds on the line → pays as Wild 5×.
        ///   - Scatter symbols never contribute to payline wins (they pay on grid).
        ///   - Match count < 3 → no win (minimum 3-of-a-kind rule).
        /// </summary>
        private decimal EvaluateLine(Symbol[,] grid, PayLine line)
        {
            // Step 1: read visible symbols along this payline
            var symbols = new Symbol[line.Positions.Length];
            for (int i = 0; i < line.Positions.Length; i++)
            {
                var (row, col) = line.Positions[i];
                symbols[i] = grid[row, col];
            }

            // Step 2: find the base symbol (first non-Wild, non-Scatter)
            Symbol? baseSymbol = null;
            for (int i = 0; i < symbols.Length; i++)
            {
                if (symbols[i] != Symbol.Wild && symbols[i] != Symbol.Scatter)
                {
                    baseSymbol = symbols[i];
                    break;
                }
            }

            // Special case: line is all Wilds
            if (baseSymbol is null)
                return _config.PayTable.GetPayout(Symbol.Wild, symbols.Length);

            // Step 3-4: count consecutive matching symbols from left
            int matchCount = 0;
            for (int i = 0; i < symbols.Length; i++)
            {
                if (symbols[i] == baseSymbol || symbols[i] == Symbol.Wild)
                    matchCount++;
                else
                    break; // chain broken — stop counting
            }

            // Step 5: look up payout (returns 0 if combination not in pay table)
            return matchCount >= 3
                ? _config.PayTable.GetPayout(baseSymbol.Value, matchCount)
                : 0m;
        }

        // ── Scatter trigger probability ────────────────────────────────────────

        /// <summary>
        /// Calculates the probability of landing minScatters or more Scatter symbols
        /// anywhere on the visible grid (Scatter is not payline-bound).
        ///
        /// Method:
        ///   1. For each reel, count how many stop positions show at least one Scatter
        ///      in the 3-row window → P(scatter visible on reel i).
        ///   2. Enumerate all 2^reelCount subsets using bitmask.
        ///   3. Sum probabilities of subsets where popcount >= minScatters.
        ///
        /// Uses actual reel stops (not independence assumption) to account for
        /// the fact that 3 visible rows are consecutive positions on the same strip.
        /// </summary>
        private decimal CalculateScatterProbability(int minScatters = 3)
        {
            // P(at least 1 Scatter visible on each reel) — computed from actual stops
            var pScatterPerReel = _expandedReels
                .Select(reel =>
                {
                    int total = reel.Length;
                    int visible = 0;

                    for (int stop = 0; stop < total; stop++)
                    {
                        // Check all 3 visible rows for this stop position
                        for (int row = 0; row < 3; row++)
                        {
                            if (reel[(stop + row) % total] == Symbol.Scatter)
                            {
                                visible++; // this stop shows a Scatter
                                break;     // one is enough — no double-counting
                            }
                        }
                    }

                    return (double)visible / total;
                })
                .ToArray();

            // Sum P over all subsets of reels with >= minScatters active reels
            decimal totalProb = 0;

            for (int mask = 0; mask < (1 << _expandedReels.Length); mask++)
            {
                if (BitOperations.PopCount((uint)mask) < minScatters) continue;

                decimal prob = 1;
                for (int i = 0; i < _expandedReels.Length; i++)
                {
                    // Multiply by P(scatter) if reel i is in the subset, else P(no scatter)
                    prob *= (mask & (1 << i)) != 0
                        ? (decimal)pScatterPerReel[i]
                        : (decimal)(1 - pScatterPerReel[i]);
                }

                totalProb += prob;
            }

            return totalProb;
        }

        // ── Bonus Monte Carlo simulation ───────────────────────────────────────

        /// <summary>
        /// Estimates E(bonus win) — average payout per triggered bonus round —
        /// using Monte Carlo simulation with parallel execution.
        ///
        /// Each thread uses an independent Random seeded by thread index
        /// to avoid both race conditions and correlated sequences.
        ///
        /// Results are merged every 1000 iterations to balance lock contention
        /// against progress bar update frequency.
        /// </summary>
        public decimal SimulateBonusRTP(int simulations = 1_000_000)
        {
            decimal totalBonusWin = 0;
            long processed = 0;
            int lastPercent = -1;
            var spinner = new[] { '|', '/', '-', '\\' };
            var lockObj = new object();

            int threadCount = Environment.ProcessorCount;
            int chunkSize = simulations / threadCount;

            Console.WriteLine();

            Parallel.For(0, threadCount, threadIdx =>
            {
                // Independent RNG per thread — avoids contention and correlation
                var rng = new Random(threadIdx * 1337);
                int count = (threadIdx == threadCount - 1)
                    ? simulations - chunkSize * (threadCount - 1) // last thread takes remainder
                    : chunkSize;

                decimal localWin = 0;

                for (int i = 0; i < count; i++)
                {
                    var (win, _, _) = SimulateSingleBonus(rng);
                    localWin += win;

                    // Flush to shared accumulator and update progress every 1000 iterations
                    if (i % 1000 == 0)
                    {
                        long current;
                        lock (lockObj)
                        {
                            processed += 1000;
                            totalBonusWin += localWin;
                            localWin = 0;
                            current = processed;

                            int percent = (int)(current * 100 / simulations);
                            if (percent != lastPercent && percent <= 100)
                            {
                                lastPercent = percent;
                                char spin = spinner[(percent / 2) % 4];
                                int bar = percent / 5;

                                decimal avgWin = current > 0 ? totalBonusWin / current : 0;

                                Console.SetCursorPosition(0, 0);
                                Console.Write($"{spin} Simulating bonus rounds...\n");
                                Console.Write($"  [{new string('#', bar)}{new string('.', 20 - bar)}] {percent,3}%\n");
                                Console.Write($"  Simulations  : {current:N0} / {simulations:N0}   \n");
                                Console.Write($"  Threads      : {threadCount}                     \n");
                                Console.Write($"  Avg bonus win: {avgWin:F2}x                      \n");
                            }
                        }
                    }
                }

                // Flush remaining iterations that didn't hit the 1000-iteration boundary
                lock (lockObj)
                {
                    totalBonusWin += localWin;
                    processed += count % 1000;
                }
            });

            decimal result = totalBonusWin / simulations;

            Console.SetCursorPosition(0, 0);
            Console.WriteLine($"✓ Bonus simulation done!                         ");
            Console.WriteLine($"  [####################] 100%                    ");
            Console.WriteLine($"  Simulations  : {simulations:N0}                ");
            Console.WriteLine($"  Threads      : {threadCount}                   ");
            Console.WriteLine($"  Avg bonus win: {result:F2}x                    ");

            return result;
        }

        // ── Single bonus round ─────────────────────────────────────────────────

        /// <summary>
        /// Simulates one complete Free Spins bonus round.
        ///
        /// Rules:
        ///   - Starts with 12 free spins.
        ///   - Each spin plays all paylines (same reel strips as base game).
        ///   - Win is multiplied by <paramref name="multiplier"/> (bonus feature).
        ///   - Landing 3+ Scatters during the bonus adds 10 retrigger spins.
        ///   - MaxWin cap is applied per spin (same as base game).
        ///
        /// Returns raw win total (not normalised by paylines) —
        /// normalisation happens in SimulateBonusRTP via pTrigger formula.
        /// </summary>
        private (decimal Win, int SpinsPlayed, int Retriggered) SimulateSingleBonus(
            Random rng, decimal multiplier = 1.82m)
        {
            int spinsLeft = 12;   // starting free spins count
            int spinsPlayed = 0;
            int retriggered = 0;
            decimal totalWin = 0;

            while (spinsLeft > 0)
            {
                spinsLeft--;
                spinsPlayed++;

                // Random stop for each reel — uniform distribution
                var stops = _expandedReels
                    .Select(reel => rng.Next(reel.Length))
                    .ToArray();

                var grid = BuildGrid(stops);
                decimal rawWin = Math.Min(EvaluateAllLinesRaw(grid), _config.MaxWin);
                decimal spinWin = rawWin / _config.PayLines.Length; // normalise to per-line bet

                totalWin += spinWin * multiplier; // apply bonus multiplier

                // Retrigger: 3+ Scatters anywhere on grid adds 10 free spins
                if (CountScattersOnGrid(grid) >= 3)
                {
                    spinsLeft += 10;
                    retriggered++;
                }
            }

            return (totalWin, spinsPlayed, retriggered);
        }

        // ── Scatter grid counter ───────────────────────────────────────────────

        /// <summary>
        /// Counts total Scatter symbols visible anywhere on the grid.
        /// Used to detect retrigger condition during bonus simulation.
        /// Scatters can appear on any row of any reel — not payline-bound.
        /// </summary>
        private int CountScattersOnGrid(Symbol[,] grid)
        {
            int count = 0;
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < grid.GetLength(1); col++)
                    if (grid[row, col] == Symbol.Scatter)
                        count++;
            return count;
        }

        // ── Reel composition report ────────────────────────────────────────────

        /// <summary>
        /// Prints a symbol probability breakdown per reel.
        /// Useful during tuning to verify that weight changes produced
        /// the intended probability distribution.
        ///
        /// Format: Symbol | count(%) per reel | Total stops
        /// </summary>
        private void PrintReelStats()
        {
            Console.WriteLine("\n── Reel composition ───────────────────────────────────");
            Console.WriteLine($"  {"Symbol",-10} " +
                              string.Join("  ", Enumerable.Range(1, _expandedReels.Length)
                                  .Select(i => $"Reel{i,2}")));

            foreach (var sym in Enum.GetValues<Symbol>())
            {
                var counts = _expandedReels.Select(r => r.Count(s => s == sym));
                var probs = _expandedReels.Select(r => (double)r.Count(s => s == sym) / r.Length * 100);

                Console.Write($"  {sym,-10} ");
                foreach (var (count, prob) in counts.Zip(probs))
                    Console.Write($"  {count,2}({prob:F1}%)");
                Console.WriteLine();
            }

            Console.WriteLine($"\n  {"Total",-10} " +
                              string.Join("  ", _expandedReels.Select(r => $"  {r.Length,2}      ")));
            Console.WriteLine("───────────────────────────────────────────────────────");
        }

        // ── Full PAR sheet entry point ─────────────────────────────────────────

        /// <summary>
        /// Runs the complete PAR sheet calculation:
        ///   1. Exact base game enumeration  → BaseRTP, HitFrequency, Variance
        ///   2. Analytical scatter probability → TriggerFreq
        ///   3. Monte Carlo bonus simulation  → BonusRTP
        ///   4. Total RTP = BaseRTP + BonusRTP
        ///
        /// Bonus RTP formula:
        ///   BonusRTP = P(trigger) × E(bonus win) / paylineCount
        ///
        /// The division by paylineCount normalises E(bonus win) to the same
        /// per-unit-bet basis as base game RTP.
        /// </summary>
        public FullParSheetResult CalculateFull()
        {
            // Step 1 — exact base game calculation
            Console.Clear();
            var baseResult = Calculate();

            // Step 2 — analytical scatter trigger probability
            decimal pTrigger = CalculateScatterProbability(minScatters: 3);

            // Step 3 — Monte Carlo bonus simulation
            Console.Clear();
            decimal avgBonusWin = SimulateBonusRTP(simulations: 1_000_000);

            // Step 4 — combine into total RTP
            decimal bonusRtp = pTrigger * avgBonusWin / _config.PayLines.Length;
            decimal totalRtp = baseResult.RTP + bonusRtp;

            // Print final report
            Console.Clear();
            PrintReelStats();
            Console.WriteLine("╔══════════════════════════════════════════════════╗");
            Console.WriteLine("║              PAR SHEET — FINAL RESULTS           ║");
            Console.WriteLine("╠══════════════════════════════════════════════════╣");
            Console.WriteLine($"║  Base Game RTP   : {baseResult.RTP,8:P2}                    ║");
            Console.WriteLine($"║  Hit Frequency   : {baseResult.HitFrequency,8:P2}                    ║");
            Console.WriteLine($"║  Variance        : {baseResult.Variance,8:F2}                    ║");
            Console.WriteLine("╠══════════════════════════════════════════════════╣");
            Console.WriteLine($"║  Trigger Freq    :  1 in {1m / pTrigger,5:F0} spins               ║");
            Console.WriteLine($"║  Avg Bonus Win   : {avgBonusWin,8:F2}x                    ║");
            Console.WriteLine($"║  Bonus RTP       : {bonusRtp,8:P2}                    ║");
            Console.WriteLine("╠══════════════════════════════════════════════════╣");
            Console.WriteLine($"║  TOTAL RTP       : {totalRtp,8:P2}                    ║");
            Console.WriteLine("╚══════════════════════════════════════════════════╝");

            return new FullParSheetResult(
                BaseRTP: baseResult.RTP,
                BonusRTP: bonusRtp,
                TotalRTP: totalRtp,
                HitFrequency: baseResult.HitFrequency,
                Variance: baseResult.Variance,
                TriggerFreq: pTrigger
            );
        }
    }

    /// <summary>
    /// Final PAR sheet output — all values normalised to per-unit-bet.
    /// RTP values are in decimal form (0.96 = 96%).
    /// </summary>
    public record FullParSheetResult(
        decimal BaseRTP,        // base game return to player
        decimal BonusRTP,       // bonus round contribution to total RTP
        decimal TotalRTP,       // BaseRTP + BonusRTP
        decimal HitFrequency,   // fraction of spins with at least one winning line
        decimal Variance,       // E[X²] - (E[X])² — payout spread measure
        decimal TriggerFreq     // probability of triggering the bonus on any given spin
    );
}