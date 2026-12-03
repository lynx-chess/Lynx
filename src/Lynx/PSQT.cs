using Lynx.Model;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using static Lynx.TunableEvalParameters;

namespace Lynx;

public static class EvaluationPSQTs
{
    /// <summary>
    /// Horizontally mirrored: they describe a king on files e-h and are reused for files a-d
    /// </summary>
    public const int TunedPSQTBucketCount = 12;

    /// <summary>
    /// Needed because each <see cref="_packedPSQT"/> is the sum of friend and enemy values, and both are mirrored independently (by their own king).
    /// Expanded bucket b >= <see cref="TunedPSQTBucketCount"/> is the horizontal mirror of tuned bucket b - <see cref="TunedPSQTBucketCount"/>
    /// </summary>
    public const int PSQTExpandedBucketCount = 2 * TunedPSQTBucketCount;

#pragma warning disable S4663 // Comments should not be empty - comes from C++
    public static ReadOnlySpan<int> PSQTBucketLayout =>
    [
        23, 22, 21, 20, 8, 9, 10, 11,
        23, 22, 21, 20, 8, 9, 10, 11,
        23, 22, 21, 20, 8, 9, 10, 11,
        23, 22, 21, 20, 8, 9, 10, 11,
        19, 18, 17, 16, 4, 5, 6, 7,
        19, 18, 17, 16, 4, 5, 6, 7,
        19, 18, 17, 16, 4, 5, 6, 7,
        15, 14, 13, 12, 0, 1, 2, 3, //
    ];
#pragma warning restore S4663 // Comments should not be empty

    /// <summary>
    /// Tuned bucket, [0, <see cref="TunedPSQTBucketCount"/>)
    /// </summary>
    public static int TunedBucket(int expandedBucket) => expandedBucket % TunedPSQTBucketCount;

    public static int MirrorMask(int expandedBucket) => expandedBucket >= TunedPSQTBucketCount ? 7 : 0;

    /// <summary>
    /// PSQTExpandedBucketCount x PSQTExpandedBucketCount x 12 x 64
    /// </summary>
    internal static readonly int[] _packedPSQT = GC.AllocateArray<int>(PSQTExpandedBucketCount * PSQTExpandedBucketCount * 12 * 64, pinned: true);

    static EvaluationPSQTs()
    {
        short[][][][] mgPositionalTables =
        [
            [
                MiddleGamePawnTable,
                MiddleGameKnightTable,
                MiddleGameBishopTable,
                MiddleGameRookTable,
                MiddleGameQueenTable,
                MiddleGameKingTable,
            ],
            [
                MiddleGameEnemyPawnTable,
                MiddleGameEnemyKnightTable,
                MiddleGameEnemyBishopTable,
                MiddleGameEnemyRookTable,
                MiddleGameEnemyQueenTable,
                MiddleGameEnemyKingTable,
            ],
        ];

        short[][][][] egPositionalTables =
        [
            [
                EndGamePawnTable,
                EndGameKnightTable,
                EndGameBishopTable,
                EndGameRookTable,
                EndGameQueenTable,
                EndGameKingTable,
            ],
            [
                EndGameEnemyPawnTable,
                EndGameEnemyKnightTable,
                EndGameEnemyBishopTable,
                EndGameEnemyRookTable,
                EndGameEnemyQueenTable,
                EndGameEnemyKingTable,
            ],
        ];

        for (int friendBucket = 0; friendBucket < PSQTExpandedBucketCount; ++friendBucket)
        {
            var tunedFriendBucket = TunedBucket(friendBucket);
            var friendMirror = MirrorMask(friendBucket);

            for (int enemyBucket = 0; enemyBucket < PSQTExpandedBucketCount; ++enemyBucket)
            {
                var tunedEnemyBucket = TunedBucket(enemyBucket);
                var enemyMirror = MirrorMask(enemyBucket);

                for (int piece = (int)Piece.P; piece <= (int)Piece.K; ++piece)
                {
                    for (int sq = 0; sq < 64; ++sq)
                    {
                        const int Friend = 0;
                        const int Enemy = 1;

                        var friendSquare = sq ^ friendMirror;
                        var enemySquare = sq ^ enemyMirror;

                        ref var whitePieceEntry = ref PSQT(friendBucket, enemyBucket, piece, sq);
                        ref var blackPieceEntry = ref PSQT(friendBucket, enemyBucket, piece + 6, sq);

                        whitePieceEntry =
                            Utils.Pack(
                                (short)(MiddleGamePieceValues[Friend][tunedFriendBucket][piece] + mgPositionalTables[Friend][piece][tunedFriendBucket][friendSquare]),
                                (short)(EndGamePieceValues[Friend][tunedFriendBucket][piece] + egPositionalTables[Friend][piece][tunedFriendBucket][friendSquare]))
                            + Utils.Pack(
                                (short)(MiddleGamePieceValues[Enemy][tunedEnemyBucket][piece] + mgPositionalTables[Enemy][piece][tunedEnemyBucket][enemySquare]),
                                (short)(EndGamePieceValues[Enemy][tunedEnemyBucket][piece] + egPositionalTables[Enemy][piece][tunedEnemyBucket][enemySquare]));

                        blackPieceEntry =
                            Utils.Pack(
                                (short)(MiddleGamePieceValues[Friend][tunedFriendBucket][piece + 6] - mgPositionalTables[Friend][piece][tunedFriendBucket][friendSquare ^ 56]),
                                (short)(EndGamePieceValues[Friend][tunedFriendBucket][piece + 6] - egPositionalTables[Friend][piece][tunedFriendBucket][friendSquare ^ 56]))
                            + Utils.Pack(
                                (short)(MiddleGamePieceValues[Enemy][tunedEnemyBucket][piece + 6] - mgPositionalTables[Enemy][piece][tunedEnemyBucket][enemySquare ^ 56]),
                                (short)(EndGamePieceValues[Enemy][tunedEnemyBucket][piece + 6] - egPositionalTables[Enemy][piece][tunedEnemyBucket][enemySquare ^ 56]));
                    }
                }
            }
        }
    }

    /// <summary>
    /// [PSQTExpandedBucketCount][PSQTExpandedBucketCount][12][64]
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref int PSQT(int friendBucket, int enemyBucket, int piece, int square)
    {
        const int friendBucketOffset = PSQTExpandedBucketCount * 12 * 64;
        const int enemyBucketOffset = 12 * 64;
        const int pieceOffset = 64;

        var index = (friendBucket * friendBucketOffset)
            + (enemyBucket * enemyBucketOffset)
            + (piece * pieceOffset)
            + square;

        Debug.Assert(index >= 0 && index < _packedPSQT.Length);

        return ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_packedPSQT), index);
    }
}
