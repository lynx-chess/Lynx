using Lynx.Model;
using NUnit.Framework;

using static Lynx.EvaluationPSQTs;
using static Lynx.TunableEvalParameters;

namespace Lynx.Test;

public class PSQTTest
{
    [Test]
    public void PackedEvaluation()
    {
        short[][][] mgFriend =
        [
            MiddleGamePawnTable,
            MiddleGameKnightTable,
            MiddleGameBishopTable,
            MiddleGameRookTable,
            MiddleGameQueenTable,
            MiddleGameKingTable
        ];

        short[][][] egFriend =
        [
            EndGamePawnTable,
            EndGameKnightTable,
            EndGameBishopTable,
            EndGameRookTable,
            EndGameQueenTable,
            EndGameKingTable
        ];

        short[][][] mgEnemy =
        [
            MiddleGameEnemyPawnTable,
            MiddleGameEnemyKnightTable,
            MiddleGameEnemyBishopTable,
            MiddleGameEnemyRookTable,
            MiddleGameEnemyQueenTable,
            MiddleGameEnemyKingTable
        ];

        short[][][] egEnemy =
        [
            EndGameEnemyPawnTable,
            EndGameEnemyKnightTable,
            EndGameEnemyBishopTable,
            EndGameEnemyRookTable,
            EndGameEnemyQueenTable,
            EndGameEnemyKingTable
        ];

        for (int expandedFriendBucket = 0; expandedFriendBucket < PSQTExpandedBucketCount; ++expandedFriendBucket)
        {
            var friendBucket = expandedFriendBucket % TunedPSQTBucketCount;
            var friendFileFlip = expandedFriendBucket >= TunedPSQTBucketCount ? 7 : 0;

            for (int expandedEnemyBucket = 0; expandedEnemyBucket < PSQTExpandedBucketCount; ++expandedEnemyBucket)
            {
                var enemyBucket = expandedEnemyBucket % TunedPSQTBucketCount;
                var enemyFileFlip = expandedEnemyBucket >= TunedPSQTBucketCount ? 7 : 0;

                for (int piece = (int)Piece.P; piece <= (int)Piece.k; ++piece)
                {
                    for (int sq = 0; sq < 64; ++sq)
                    {
                        int mg, eg;

                        if (piece < (int)Piece.p) // white piece
                        {
                            var friendSq = sq ^ friendFileFlip;
                            var enemySq = sq ^ enemyFileFlip;

                            mg =
                                MiddleGamePieceValues[0][friendBucket][piece] + mgFriend[piece][friendBucket][friendSq]
                                + MiddleGamePieceValues[1][enemyBucket][piece] + mgEnemy[piece][enemyBucket][enemySq];

                            eg =
                                EndGamePieceValues[0][friendBucket][piece] + egFriend[piece][friendBucket][friendSq]
                                + EndGamePieceValues[1][enemyBucket][piece] + egEnemy[piece][enemyBucket][enemySq];
                        }
                        else // black piece
                        {
                            int basePiece = piece - 6;
                            // Mirror square and subtract (equivalent to adding the pre-negated table)
                            var friendMirror = sq ^ 56 ^ friendFileFlip;
                            var enemyMirror = sq ^ 56 ^ enemyFileFlip;

                            mg =
                                MiddleGamePieceValues[0][friendBucket][piece] - mgFriend[basePiece][friendBucket][friendMirror]
                                + MiddleGamePieceValues[1][enemyBucket][piece] - mgEnemy[basePiece][enemyBucket][enemyMirror];

                            eg =
                                EndGamePieceValues[0][friendBucket][piece] - egFriend[basePiece][friendBucket][friendMirror]
                                + EndGamePieceValues[1][enemyBucket][piece] - egEnemy[basePiece][enemyBucket][enemyMirror];
                        }

                        var packed = PSQT(expandedFriendBucket, expandedEnemyBucket, piece, sq);
                        Assert.AreEqual(mg, Utils.UnpackMG(packed), $"MG mismatch piece {piece} sq {sq} fb {expandedFriendBucket} eb {expandedEnemyBucket}");
                        Assert.AreEqual(eg, Utils.UnpackEG(packed), $"EG mismatch piece {piece} sq {sq} fb {expandedFriendBucket} eb {expandedEnemyBucket}");
                    }
                }
            }
        }
    }

    /// <summary>
    /// The king buckets in <see cref="TunableEvalParameters"/> and <see cref="EvaluationParams"/> are the tuned ones
    /// </summary>
    [Test]
    public void TunedBucketCount()
    {
        short[][][] psqts =
        [
            MiddleGamePawnTable, MiddleGameKnightTable, MiddleGameBishopTable, MiddleGameRookTable, MiddleGameQueenTable, MiddleGameKingTable,
            EndGamePawnTable, EndGameKnightTable, EndGameBishopTable, EndGameRookTable, EndGameQueenTable, EndGameKingTable,
            MiddleGameEnemyPawnTable, MiddleGameEnemyKnightTable, MiddleGameEnemyBishopTable, MiddleGameEnemyRookTable, MiddleGameEnemyQueenTable, MiddleGameEnemyKingTable,
            EndGameEnemyPawnTable, EndGameEnemyKnightTable, EndGameEnemyBishopTable, EndGameEnemyRookTable, EndGameEnemyQueenTable, EndGameEnemyKingTable
        ];

        foreach (var psqt in psqts)
        {
            Assert.AreEqual(TunedPSQTBucketCount, psqt.Length);
        }

        for (int friendEnemy = 0; friendEnemy < 2; ++friendEnemy)
        {
            Assert.AreEqual(TunedPSQTBucketCount, MiddleGamePieceValues[friendEnemy].Length);
            Assert.AreEqual(TunedPSQTBucketCount, EndGamePieceValues[friendEnemy].Length);
        }

        foreach (var (tuned, _, _, _) in BucketedArrays())
        {
            Assert.AreEqual(TunedPSQTBucketCount, tuned.Length);
        }
    }

    /// <summary>
    /// Mirroring a king horizontally leads to the mirrored bucket, and the tuned buckets are the ones the tuner uses
    /// </summary>
    [Test]
    public void MirroredBucketLayout()
    {
        // Tuner layout: kings on files a-d use the bucket of their horizontal mirror
        int[] tunerLayout =
        [
            11, 10, 9, 8, 8, 9, 10, 11,
            11, 10, 9, 8, 8, 9, 10, 11,
            11, 10, 9, 8, 8, 9, 10, 11,
            11, 10, 9, 8, 8, 9, 10, 11,
            7, 6, 5, 4, 4, 5, 6, 7,
            7, 6, 5, 4, 4, 5, 6, 7,
            7, 6, 5, 4, 4, 5, 6, 7,
            3, 2, 1, 0, 0, 1, 2, 3,
        ];

        for (int sq = 0; sq < 64; ++sq)
        {
            var bucket = PSQTBucketLayout[sq];
            var mirroredBucket = PSQTBucketLayout[sq ^ 7];

            Assert.AreEqual(Constants.File(sq) >= 4, bucket < TunedPSQTBucketCount, $"Only kings on files e-h use the tuned buckets as they are (sq {sq})");
            Assert.AreEqual((bucket + TunedPSQTBucketCount) % PSQTExpandedBucketCount, mirroredBucket, $"sq {sq}");
            Assert.AreEqual(TunedBucket(bucket), TunedBucket(mirroredBucket), $"sq {sq}");
            Assert.AreEqual(7, MirrorMask(bucket) ^ MirrorMask(mirroredBucket), $"sq {sq}");
            Assert.AreEqual(tunerLayout[sq], TunedBucket(bucket), $"Engine and tuner king buckets don't match (sq {sq})");
        }
    }

    /// <summary>
    /// PSQT values don't change when mirroring horizontally both kings and the piece
    /// </summary>
    [Test]
    public void MirroredPSQT()
    {
        for (int friendBucket = 0; friendBucket < PSQTExpandedBucketCount; ++friendBucket)
        {
            var mirroredFriendBucket = (friendBucket + TunedPSQTBucketCount) % PSQTExpandedBucketCount;

            for (int enemyBucket = 0; enemyBucket < PSQTExpandedBucketCount; ++enemyBucket)
            {
                var mirroredEnemyBucket = (enemyBucket + TunedPSQTBucketCount) % PSQTExpandedBucketCount;

                for (int piece = (int)Piece.P; piece <= (int)Piece.k; ++piece)
                {
                    for (int sq = 0; sq < 64; ++sq)
                    {
                        Assert.AreEqual(
                            PSQT(friendBucket, enemyBucket, piece, sq),
                            PSQT(mirroredFriendBucket, mirroredEnemyBucket, piece, sq ^ 7),
                            $"piece {piece} sq {sq} fb {friendBucket} eb {enemyBucket}");
                    }
                }
            }
        }
    }

    [Test]
    public unsafe void ExpandedBucketedArrays()
    {
        foreach (var (tuned, expanded, pinned, indexedByFile) in BucketedArrays())
        {
            Assert.AreEqual(PSQTExpandedBucketCount, expanded.Length);

            for (int bucket = 0; bucket < TunedPSQTBucketCount; ++bucket)
            {
                var mirroredBucket = bucket + TunedPSQTBucketCount;

                Assert.AreEqual(tuned[bucket].Length, expanded[bucket].Length);
                Assert.AreEqual(tuned[bucket].Length, expanded[mirroredBucket].Length);
                Assert.AreEqual(indexedByFile ? 8 : 7, tuned[bucket].Length);

                for (int i = 0; i < tuned[bucket].Length; ++i)
                {
                    Assert.AreEqual(tuned[bucket][i], expanded[bucket][i], $"bucket {bucket} item {i}");
                    Assert.AreEqual(tuned[bucket][indexedByFile ? i ^ 7 : i], expanded[mirroredBucket][i], $"bucket {mirroredBucket} item {i}");
                }
            }

            // The pinned copies that the evaluation reads are flattened from the expanded arrays, not from the tuned ones
            for (int bucket = 0; bucket < PSQTExpandedBucketCount; ++bucket)
            {
                for (int i = 0; i < expanded[bucket].Length; ++i)
                {
                    Assert.AreEqual(expanded[bucket][i], ((int*)pinned)[(bucket * 8) + i], $"pinned bucket {bucket} item {i}");
                }
            }
        }
    }

    /// <summary>
    /// Pinned pointers as <see cref="nint"/>, since pointer types can't be tuple items
    /// </summary>
    private static unsafe (int[][] Tuned, int[][] Expanded, nint Pinned, bool IndexedByFile)[] BucketedArrays() =>
    [
        (EvaluationParams.PassedPawnBonus, EvaluationTablesPinned.ExpandedPassedPawnBonus, (nint)EvaluationTablesPinned.PassedPawnBonus, false),
        (EvaluationParams.PassedPawnEnemyBonus, EvaluationTablesPinned.ExpandedPassedPawnEnemyBonus, (nint)EvaluationTablesPinned.PassedPawnEnemyBonus, false),
        (EvaluationParams.PassedPawnNoEnemiesAheadBonus, EvaluationTablesPinned.ExpandedPassedPawnNoEnemiesAheadBonus, (nint)EvaluationTablesPinned.PassedPawnNoEnemiesAheadBonus, false),
        (EvaluationParams.PassedPawnNoEnemiesAheadEnemyBonus, EvaluationTablesPinned.ExpandedPassedPawnNoEnemiesAheadEnemyBonus, (nint)EvaluationTablesPinned.PassedPawnNoEnemiesAheadEnemyBonus, false),
        (EvaluationParams.OpenFileKingPenalty, EvaluationTablesPinned.ExpandedOpenFileKingPenalty, (nint)EvaluationTablesPinned.OpenFileKingPenalty, true),
        (EvaluationParams.SemiOpenFileKingPenalty, EvaluationTablesPinned.ExpandedSemiOpenFileKingPenalty, (nint)EvaluationTablesPinned.SemiOpenFileKingPenalty, true),
        (EvaluationParams.OpenFileRookBonus, EvaluationTablesPinned.ExpandedOpenFileRookBonus, (nint)EvaluationTablesPinned.OpenFileRookBonus, true),
        (EvaluationParams.SemiOpenFileRookBonus, EvaluationTablesPinned.ExpandedSemiOpenFileRookBonus, (nint)EvaluationTablesPinned.SemiOpenFileRookBonus, true),
        (EvaluationParams.OpenFileRookEnemyBonus, EvaluationTablesPinned.ExpandedOpenFileRookEnemyBonus, (nint)EvaluationTablesPinned.OpenFileRookEnemyBonus, true),
        (EvaluationParams.SemiOpenFileRookEnemyBonus, EvaluationTablesPinned.ExpandedSemiOpenFileRookEnemyBonus, (nint)EvaluationTablesPinned.SemiOpenFileRookEnemyBonus, true),
    ];
}
