using Singulink.CodeAnalysis;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Lynx.Model;

#pragma warning disable CA1051 // Do not declare visible instance fields

[NonCopyable]
[StructLayout(LayoutKind.Sequential)]
public unsafe ref struct EvaluationContext
{
    private const int AttacksCount = 12;
    private const int AttacksBySideCount = 2;
    private const int DoubleAttacksBySideCount = 2;

    public const int RequiredBufferSize = AttacksCount + AttacksBySideCount + DoubleAttacksBySideCount;

    public readonly Bitboard* Attacks;
    public readonly Bitboard* AttacksBySide;

    public readonly Bitboard* DoubleAttacksBySide;

    public int WhiteKingDanger;
    public int BlackKingDanger;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EvaluationContext(Span<Bitboard> buffer)
    {
        Debug.Assert(buffer.Length == RequiredBufferSize);

        buffer.Clear();

        // buffer comes from the stack, so it's guaranteed not to be moved
        Attacks = (Bitboard*)Unsafe.AsPointer(ref MemoryMarshal.GetReference(buffer));
        AttacksBySide = Attacks + AttacksCount;
        DoubleAttacksBySide = AttacksBySide + AttacksBySideCount;
    }

    public void Reset()
    {
        new Span<Bitboard>(Attacks, RequiredBufferSize).Clear();

        WhiteKingDanger = 0;
        BlackKingDanger = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void AddAttacks(int piece, int side, Bitboard attacks)
    {
        Attacks[piece] |= attacks;
        DoubleAttacksBySide[side] |= AttacksBySide[side] & attacks;
        AttacksBySide[side] |= attacks;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void IncreaseEnemyKingDanger(int attackingSide, int danger)
    {
        if (attackingSide == (int)Side.White)
        {
            BlackKingDanger += danger;
        }
        else
        {
            WhiteKingDanger += danger;
        }
    }
}

#pragma warning restore CA1051 // Do not declare visible instance fields
