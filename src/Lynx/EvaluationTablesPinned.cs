using static Lynx.PinnedArrays;

namespace Lynx;

/// <summary>
/// Pinned copies of the tables that <see cref="Position.StaticEvaluation"/> consumes, exposed as pointers.
/// This converts the address in a JIT constant, baked directly into the compiled code (JIT knows both the index and the length), avoiding bound checks
/// </summary>
public static unsafe class EvaluationTablesPinned
{
    public static readonly int* GamePhaseByPiece = CopyToPinnedArray(EvaluationConstants.GamePhaseByPiece.ToArray());
}
