using System;
using System.Collections.Generic;
using System.Text;

namespace RTPsim.Core.ReelConfig
{
    /// <summary>
    /// A payline is a sequence of (row, col) positions — one per reel.
    /// Classic 20-line setup covers top/mid/bottom rows + diagonals + zigzags.
    /// </summary>
    public record PayLine((int Row, int Col)[] Positions);
}
