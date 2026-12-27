#pragma warning disable IDE1006 // Naming Styles

using Lynx.Model;

namespace Lynx;

public static class EvaluationConstants
{
    /// <summary>
    /// 20_000 games, 20+0.2, 8moves_v3.epd, no draw or win adj.
    /// Retained (W,D,L) = (255778, 1133525, 258436) positions.
    /// </summary>
    public const int EvalNormalizationCoefficient = 119;

    public static ReadOnlySpan<double> As => [-67.76492157, 235.07770928, -265.49800799, 216.72078173];

    public static ReadOnlySpan<double> Bs => [9.39499192, -0.02030904, 11.00261578, 34.82067134];

    public static ReadOnlySpan<int> GamePhaseByPiece =>
    [
        0, 1, 1, 2, 4, 0,
        0, 1, 1, 2, 4, 0,
    ];

    public const int MaxPhase = 24;

    public const int MaxKingDanger = 2048;

    /// <summary>
    /// 2 x (<see cref="Configuration.EngineSettings.MaxDepth"/> + <see cref="Constants.ArrayDepthMargin"/>) x <see cref="Constants.MaxNumberOfPseudolegalMovesInAPosition"/>
    /// </summary>
    public static readonly int[][][] LMRReductions = new int[2][][];

    public static readonly int[] HistoryBonus = new int[Configuration.EngineSettings.MaxDepth + Constants.ArrayDepthMargin];
    public static readonly int[] HistoryMalus = new int[Configuration.EngineSettings.MaxDepth + Constants.ArrayDepthMargin];

    public static readonly Bitboard[] KingRing = new Bitboard[64];

    /// <summary>
    /// 2 x 8, side x king file
    /// The four files closer to the king (a-d, c-f or e-h), and the five relative bottom ranks
    /// </summary>
    public static readonly Bitboard[] KingFlank = new Bitboard[2 * 8];

    public const int LMRScaleFactor = 100;

    public const int CorrectionHistoryScale = 256;

    public const int CorrHistScaleFactor = 100;

    static unsafe EvaluationConstants()
    {
        var depthCount = HistoryBonus.Length;

        var quietReductions = LMRReductions[0] = new int[depthCount][];
        var noisyReductions = LMRReductions[1] = new int[depthCount][];

        for (int searchDepth = 1; searchDepth < depthCount; ++searchDepth)    // Depth > 0 or we'd be in QSearch
        {
            quietReductions[searchDepth] = new int[Constants.MaxNumberOfPseudolegalMovesInAPosition];
            noisyReductions[searchDepth] = new int[Constants.MaxNumberOfPseudolegalMovesInAPosition];
        }

        CalculateSearchTables();

        for (int square = 0; square < 64; ++square)
        {
            KingRing[square] = Attacks.KingAttacks[square];

            var rank = Constants.Rank(square);

            if (rank == 0)
            {
                KingRing[square] |= KingRing[square].ShiftUp();
            }
            else if (rank == 7)
            {
                KingRing[square] |= KingRing[square].ShiftDown();
            }
        }

        for (int kingFile = 0; kingFile < 8; ++kingFile)
        {
            var firstFile = kingFile switch
            {
                <= 2 => 0,
                <= 4 => 2,
                _ => 4
            };

            var files = Constants.LeftSide << firstFile;

            KingFlank[((int)Side.White * 8) + kingFile] = files & Constants.Ranks1to5;
            KingFlank[((int)Side.Black * 8) + kingFile] = files & Constants.Ranks4to8;
        }
    }

    /// <summary>
    /// Fills <see cref="LMRReductions"/>, <see cref="HistoryBonus"/> and <see cref="HistoryMalus"/> from <see cref="Configuration.EngineSettings"/>,
    /// overwriting the existing arrays.
    /// Called again when those settings change at runtime, see <see cref="SearchTablesPinned.Refresh"/>
    /// </summary>
    internal static void CalculateSearchTables()
    {
        var quietReductions = LMRReductions[0];
        var noisyReductions = LMRReductions[1];

        // Arrays' length instead of the current MaxDepth: tables are allocated once
        for (int searchDepth = 1; searchDepth < HistoryBonus.Length; ++searchDepth)    // Depth > 0 or we'd be in QSearch
        {
            var clampedDepth = Math.Min(searchDepth, Configuration.EngineSettings.MaxDepth);

            for (int movesSearchedCount = 1; movesSearchedCount < Constants.MaxNumberOfPseudolegalMovesInAPosition; ++movesSearchedCount) // movesSearchedCount > 0 or we wouldn't be applying LMR
            {
                quietReductions[searchDepth][movesSearchedCount] = Convert.ToInt32(Math.Round(
                    LMRScaleFactor *
                    (Configuration.EngineSettings.LMR_Base_Quiet + (Math.Log(movesSearchedCount) * Math.Log(clampedDepth) / Configuration.EngineSettings.LMR_Divisor_Quiet))));

                noisyReductions[searchDepth][movesSearchedCount] = Convert.ToInt32(Math.Round(
                    LMRScaleFactor *
                    (Configuration.EngineSettings.LMR_Base_Noisy + (Math.Log(movesSearchedCount) * Math.Log(clampedDepth) / Configuration.EngineSettings.LMR_Divisor_Noisy))));
            }

            HistoryBonus[searchDepth] = Math.Min(
                Configuration.EngineSettings.History_Bonus_MaxIncrement,
                Configuration.EngineSettings.History_Bonus_Constant
                + (Configuration.EngineSettings.History_Bonus_Linear * clampedDepth)
                + (Configuration.EngineSettings.History_Bonus_Quadratic * clampedDepth * clampedDepth));

            HistoryMalus[searchDepth] = Math.Min(
                Configuration.EngineSettings.History_Malus_MaxDecrement,
                Configuration.EngineSettings.History_Malus_Constant
                + (Configuration.EngineSettings.History_Malus_Linear * clampedDepth)
                + (Configuration.EngineSettings.History_Malus_Quadratic * clampedDepth * clampedDepth));
        }
    }

    /// <summary>
    /// MVV LVA [attacker,victim] 12x11
    /// Original based on
    /// https://github.com/maksimKorzh/chess_programming/blob/master/src/bbc/move_ordering_intro/bbc.c#L2406
    ///             (Victims)   Pawn Knight Bishop  Rook   Queen  King
    /// (Attackers)
    ///       Pawn              105    205    305    405    505    0
    ///     Knight              104    204    304    404    504    0
    ///     Bishop              103    203    303    403    503    0
    ///       Rook              102    202    302    402    502    0
    ///      Queen              101    201    301    401    501    0
    ///       King              100    200    300    400    500    0
    /// </summary>
    public static readonly int[][] MostValuableVictimLeastValuableAttacker =
    [         //    P     N     B     R      Q  K    p    n      b    r      q          k
        /* P */ [   0,    0,    0,    0,     0, 0,  1500, 4000, 4500, 5500, 11500 ], // 0],
        /* N */ [   0,    0,    0,    0,     0, 0,  1400, 3900, 4400, 5400, 11400 ], // 0],
        /* B */ [   0,    0,    0,    0,     0, 0,  1300, 3800, 4300, 5300, 11300 ], // 0],
        /* R */ [   0,    0,    0,    0,     0, 0,  1200, 3700, 4200, 5200, 11200 ], // 0],
        /* Q */ [   0,    0,    0,    0,     0, 0,  1100, 3600, 4100, 5100, 11100 ], // 0],
        /* K */ [   0,    0,    0,    0,     0, 0,  1000, 3500, 4001, 5000, 11000 ], // 0],
        /* p */ [1500, 4000, 4500, 5500, 11500, 0,     0,    0,    0,    0,     0 ], // 0],
        /* n */ [1400, 3900, 4400, 5400, 11400, 0,     0,    0,    0,    0,     0 ], // 0],
        /* b */ [1300, 3800, 4300, 5300, 11300, 0,     0,    0,    0,    0,     0 ], // 0],
        /* r */ [1200, 3700, 4200, 5200, 11200, 0,     0,    0,    0,    0,     0 ], // 0],
        /* q */ [1100, 3600, 4100, 5100, 11100, 0,     0,    0,    0,    0,     0 ], // 0],
        /* k */ [1000, 3500, 4001, 5000, 11000, 0,     0,    0,    0,    0,     0 ], // 0]
    ];

    public static ReadOnlySpan<int> MVV_PieceValues =>
    [
        1000, 3500, 4000, 5000, 11000, 0,
        1000, 3500, 4000, 5000, 11000, 0,
        0,
    ];

    /// <summary>
    /// Base absolute checkmate evaluation value. Actual absolute evaluations are lower than this one
    /// </summary>
    public const int CheckMateBaseEvaluation = 29_000;

    /// <summary>
    /// Max eval, including checkmate values
    /// </summary>
    public const int MaxEval = 32_000;  // CheckMateBaseEvaluation + (Constants.AbsoluteMaxDepth + 45) * 10;

    /// <summary>
    /// Min eval, including checkmate values
    /// </summary>
    public const int MinEval = -32_000;    // -CheckMateBaseEvaluation - (Constants.AbsoluteMaxDepth + 45) * 10;

    /// <summary>
    /// Eval when the game is unavoidably drawn (threefold repetition, 50-move rule, insufficient material, etc.)
    /// </summary>
    public const int DrawScore = 0;

    /// <summary>
    /// Minimum evaluation for a position to be White checkmate
    /// </summary>
    public const int PositiveCheckmateDetectionLimit = 26_000; // CheckMateBaseEvaluation - (Constants.AbsoluteMaxDepth + 45) * 10;

    /// <summary>
    /// Maximum evaluation for a position to be Black checkmate
    /// </summary>
    public const int NegativeCheckmateDetectionLimit = -26_000; // -CheckMateBaseEvaluation + (Constants.AbsoluteMaxDepth + 45) * 10;

    public const int MaxMate = 1500; // Utils.CalculateMateInX(PositiveCheckmateDetectionLimit + 1);

    public const int MinMate = -1500; // Utils.CalculateMateInX(NegativeCheckmateDetectionLimit -1);

    /// <summary>
    /// Max static eval. It doesn't include checkmate values and it's below <see cref="PositiveCheckmateDetectionLimit"/>
    /// </summary>
    public const int MaxStaticEval = PositiveCheckmateDetectionLimit - 1;

    /// <summary>
    /// Min static eval. It doesn't include checkmate values and it's above <see cref="NegativeCheckmateDetectionLimit"/>
    /// </summary>
    public const int MinStaticEval = NegativeCheckmateDetectionLimit + 1;

    /// <summary>
    /// Outside of the evaluation ranges (higher than <see cref="MaxEval"/>)
    /// </summary>
    public const int NoScore = -32_666;

    /// <summary>
    /// Evaluation to be returned when there's one single legal move.
    /// It needs to be positive or negative high enough to avoid draw adjudications
    /// It needs to be negative low enough or positive to avoid loss adjudications
    /// </summary>
    public const int SingleMoveScore = 66;

    /// <summary>
    /// It needs to be positive or negative high enough to avoid draw adjudications
    /// It needs to be negative low enough or positive to avoid loss adjudications
    /// It needs to be negative low or positive low enough to prevent 'emergency moves' from being chosen over real moves,
    /// especially if those other moves have positive scores
    /// </summary>
    public const int EmergencyMoveScore = -66;

    #region Move ordering

    public const int TTMoveScoreValue = 2_097_152;

    public const int QueenPromotionWithCaptureBaseValue = GoodCaptureMoveBaseScoreValue + PromotionMoveScoreValue;

    public const int GoodCaptureMoveBaseScoreValue = 1_048_576;

    public const int GoodCaptureMoveCutoff = FirstKillerMoveValue;

    public const int FirstKillerMoveValue = 524_288;

    public const int SecondKillerMoveValue = 262_144;

    public const int CounterMoveValue = 65_536;

    // Revisit bad capture pruning in NegaMax.cs if order changes and promos aren't the lowest before bad captures
    public const int PromotionMoveScoreValue = 32_768;

    public const int BadCaptureMoveBaseScoreValue = 16_384;

    //public const int MaxHistoryMoveValue => Configuration.EngineSettings.MaxHistoryMoveValue;

    /// <summary>
    /// Negative offset to ensure history move scores don't reach other move ordering values
    /// </summary>
    public const int BaseMoveScore = int.MinValue / 2;

    /// <summary>
    /// Ordering malus for knights and bishops attacked by pawns
    /// </summary>
    public const int LesserAttackerMinorScore = 4_096;

    /// <summary>
    /// Ordering malus for rooks attacked by pawns, knights or bishops
    /// </summary>
    public const int LesserAttackerRookScore = 7_168;

    /// <summary>
    /// Ordering malus for queens attacked by pawns, knights, bishops or rooks
    /// </summary>
    public const int LesserAttackerQueenScore = 14_336;

    #endregion

    public const int ContinuationHistoryPlyCount = 2;
}

#pragma warning restore IDE1006 // Naming Styles
