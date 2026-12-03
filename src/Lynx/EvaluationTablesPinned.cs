using System.Diagnostics;

using static Lynx.PinnedArrays;

namespace Lynx;

/// <summary>
/// Pinned copies of the tables that <see cref="Position.StaticEvaluation"/> consumes, exposed as pointers.
/// This converts the address in a JIT constant, baked directly into the compiled code (JIT knows both the index and the length), avoiding bound checks
/// </summary>
public static unsafe class EvaluationTablesPinned
{
    public static readonly int* PieceProtectedByPawnBonus = CopyToPinnedArray(EvaluationParams.PieceProtectedByPawnBonus);
    public static readonly int* TotalKingRingAttacksBonus = CopyToPinnedArray(EvaluationParams.TotalKingRingAttacksBonus);
    public static readonly int* PawnIslandsBonus = CopyToPinnedArray(EvaluationParams.PawnIslandsBonus);
    public static readonly int* KingMobilityBonus = CopyToPinnedArray(EvaluationParams.KingMobilityBonus);
    public static readonly int* VirtualKingMobilityBonus = CopyToPinnedArray(EvaluationParams.VirtualKingMobilityBonus);
    public static readonly int* UnsafeCheckBonus = CopyToPinnedArray(EvaluationParams.UnsafeCheckBonus);
    public static readonly int* SafeCheckBonus = CopyToPinnedArray(EvaluationParams.SafeCheckBonus);
    public static readonly int* RookMobilityBonus = CopyToPinnedArray(EvaluationParams.RookMobilityBonus);
    public static readonly int* QueenMobilityBonus = CopyToPinnedArray(EvaluationParams.QueenMobilityBonus);
    public static readonly int* PawnPhalanxBonus = CopyToPinnedArray(EvaluationParams.PawnPhalanxBonus);
    public static readonly int* PassedPawnPushBonus = CopyToPinnedArray(EvaluationParams.PassedPawnPushBonus);
    public static readonly int* KnightMobilityBonus = CopyToPinnedArray(EvaluationParams.KnightMobilityBonus);
    public static readonly int* IsolatedPawnPenalty = CopyToPinnedArray(EvaluationParams.IsolatedPawnPenalty);
    public static readonly int* FriendlyKingDistanceToPassedPawnBonus = CopyToPinnedArray(EvaluationParams.FriendlyKingDistanceToPassedPawnBonus);
    public static readonly int* EnemyKingDistanceToPassedPawnPenalty = CopyToPinnedArray(EvaluationParams.EnemyKingDistanceToPassedPawnPenalty);
    public static readonly int* DoubledPawnPenalty = CopyToPinnedArray(EvaluationParams.DoubledPawnPenalty);
    public static readonly int* ConnectedRooksBonus = CopyToPinnedArray(EvaluationParams.ConnectedRooksBonus);
    public static readonly int* BishopMobilityBonus = CopyToPinnedArray(EvaluationParams.BishopMobilityBonus);
    public static readonly int* BadBishop_SameColorPawnsPenalty = CopyToPinnedArray(EvaluationParams.BadBishop_SameColorPawnsPenalty);
    public static readonly int* BadBishop_BlockedCentralPawnsPenalty = CopyToPinnedArray(EvaluationParams.BadBishop_BlockedCentralPawnsPenalty);
    public static readonly int* BackwardsPawnPenalty = CopyToPinnedArray(EvaluationParams.BackwardsPawnPenalty);

    // King-bucketed tables: [EvaluationPSQTs.PSQTExpandedBucketCount][x]
    internal static readonly int[][] ExpandedPassedPawnBonus = ExpandBuckets(EvaluationParams.PassedPawnBonus, indexedByFile: false);
    internal static readonly int[][] ExpandedPassedPawnEnemyBonus = ExpandBuckets(EvaluationParams.PassedPawnEnemyBonus, indexedByFile: false);
    internal static readonly int[][] ExpandedPassedPawnNoEnemiesAheadBonus = ExpandBuckets(EvaluationParams.PassedPawnNoEnemiesAheadBonus, indexedByFile: false);
    internal static readonly int[][] ExpandedPassedPawnNoEnemiesAheadEnemyBonus = ExpandBuckets(EvaluationParams.PassedPawnNoEnemiesAheadEnemyBonus, indexedByFile: false);
    internal static readonly int[][] ExpandedOpenFileKingPenalty = ExpandBuckets(EvaluationParams.OpenFileKingPenalty, indexedByFile: true);
    internal static readonly int[][] ExpandedSemiOpenFileKingPenalty = ExpandBuckets(EvaluationParams.SemiOpenFileKingPenalty, indexedByFile: true);
    internal static readonly int[][] ExpandedOpenFileRookBonus = ExpandBuckets(EvaluationParams.OpenFileRookBonus, indexedByFile: true);
    internal static readonly int[][] ExpandedOpenFileRookEnemyBonus = ExpandBuckets(EvaluationParams.OpenFileRookEnemyBonus, indexedByFile: true);
    internal static readonly int[][] ExpandedSemiOpenFileRookBonus = ExpandBuckets(EvaluationParams.SemiOpenFileRookBonus, indexedByFile: true);
    internal static readonly int[][] ExpandedSemiOpenFileRookEnemyBonus = ExpandBuckets(EvaluationParams.SemiOpenFileRookEnemyBonus, indexedByFile: true);

    public static readonly int* PassedPawnBonus = FlattenToPinnedArray(ExpandedPassedPawnBonus, stride: 8);
    public static readonly int* PassedPawnEnemyBonus = FlattenToPinnedArray(ExpandedPassedPawnEnemyBonus, stride: 8);
    public static readonly int* PassedPawnNoEnemiesAheadBonus = FlattenToPinnedArray(ExpandedPassedPawnNoEnemiesAheadBonus, stride: 8);
    public static readonly int* PassedPawnNoEnemiesAheadEnemyBonus = FlattenToPinnedArray(ExpandedPassedPawnNoEnemiesAheadEnemyBonus, stride: 8);
    public static readonly int* OpenFileKingPenalty = FlattenToPinnedArray(ExpandedOpenFileKingPenalty, stride: 8);
    public static readonly int* SemiOpenFileKingPenalty = FlattenToPinnedArray(ExpandedSemiOpenFileKingPenalty, stride: 8);
    public static readonly int* OpenFileRookBonus = FlattenToPinnedArray(ExpandedOpenFileRookBonus, stride: 8);
    public static readonly int* OpenFileRookEnemyBonus = FlattenToPinnedArray(ExpandedOpenFileRookEnemyBonus, stride: 8);
    public static readonly int* SemiOpenFileRookBonus = FlattenToPinnedArray(ExpandedSemiOpenFileRookBonus, stride: 8);
    public static readonly int* SemiOpenFileRookEnemyBonus = FlattenToPinnedArray(ExpandedSemiOpenFileRookEnemyBonus, stride: 8);

    public static readonly int[][] DefendedThreatsBonusByPiece = [[], EvaluationParams.KnightThreatsBonus_Defended, EvaluationParams.BishopThreatsBonus_Defended, EvaluationParams.RookThreatsBonus_Defended, EvaluationParams.QueenThreatsBonus_Defended, EvaluationParams.KingThreatsBonus_Defended];
    public static readonly int* DefendedThreatsBonus = FlattenToPinnedArray(DefendedThreatsBonusByPiece, stride: 8);

    public static readonly int[][] UndefendedThreatsBonusByPiece = [[], EvaluationParams.KnightThreatsBonus, EvaluationParams.BishopThreatsBonus, EvaluationParams.RookThreatsBonus, EvaluationParams.QueenThreatsBonus, EvaluationParams.KingThreatsBonus];
    public static readonly int* UndefendedThreatsBonus = FlattenToPinnedArray(UndefendedThreatsBonusByPiece, stride: 8);

    public static readonly ulong* KingRing = CopyToPinnedArray(EvaluationConstants.KingRing);

    public static readonly ulong* WhitePassedPawnMasks = CopyToPinnedArray(Masks.WhitePassedPawnMasks);
    public static readonly ulong* BlackPassedPawnMasks = CopyToPinnedArray(Masks.BlackPassedPawnMasks);
    public static readonly ulong* RankMasks = CopyToPinnedArray(Masks.RankMasks);
    public static readonly ulong* IsolatedPawnMasks = CopyToPinnedArray(Masks.IsolatedPawnMasks);

    public static readonly int* ChebyshevDistance = FlattenToPinnedArray(Constants.ChebyshevDistance, stride: 64);

    public static readonly int* GamePhaseByPiece = CopyToPinnedArray(EvaluationConstants.GamePhaseByPiece.ToArray());

    /// <summary>
    /// [<see cref="EvaluationPSQTs.TunedPSQTBucketCount"/>][x] -> [<see cref="EvaluationPSQTs.PSQTExpandedBucketCount"/>][x],
    /// reversing the items of the mirrored buckets when they're <paramref name="indexedByFile"/>
    /// </summary>
    private static int[][] ExpandBuckets(int[][] tunedBuckets, bool indexedByFile)
    {
        var result = new int[EvaluationPSQTs.PSQTExpandedBucketCount][];

        for (int bucket = 0; bucket < EvaluationPSQTs.PSQTExpandedBucketCount; ++bucket)
        {
            var tunedBucket = tunedBuckets[EvaluationPSQTs.TunedBucket(bucket)];

            if (indexedByFile && EvaluationPSQTs.MirrorMask(bucket) != 0)
            {
                Debug.Assert(tunedBucket.Length == 8);

                var mirroredBucket = new int[tunedBucket.Length];
                for (int file = 0; file < mirroredBucket.Length; ++file)
                {
                    mirroredBucket[file] = tunedBucket[file ^ 7];
                }

                result[bucket] = mirroredBucket;
            }
            else
            {
                result[bucket] = tunedBucket;
            }
        }

        return result;
    }
}
