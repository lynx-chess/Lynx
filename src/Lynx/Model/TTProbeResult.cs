using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Lynx.Model;

#pragma warning disable CA1051 // Do not declare visible instance fields

[StructLayout(LayoutKind.Sequential)]
public readonly ref struct TTProbeResult
{
    public readonly int Score = EvaluationConstants.NoScore;

    public readonly int StaticEval = EvaluationConstants.NoScore;

    public readonly int Depth;

    public readonly short BestMove;

    public readonly NodeType NodeType;

    public readonly bool WasPv;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TTProbeResult(int score, short bestMove, NodeType nodeType, int staticEval, int depth, bool wasPv)
    {
        Score = score;
        BestMove = bestMove;
        NodeType = nodeType;
        StaticEval = staticEval;
        Depth = depth;
        WasPv = wasPv;
    }
}

#pragma warning restore CA1051 // Do not declare visible instance fields
