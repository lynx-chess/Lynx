using Lynx.Model;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Lynx;

/// <summary>
/// Implementation based on Stormphrax, some comments and clarifications from Altair
/// </summary>
public static unsafe class SEE
{
    #pragma warning disable IDE0055 // Discard formatting in this region

    internal static ReadOnlySpan<int> PieceValues =>
    [
        100, 450, 450, 650, 1250, 0,
        100, 450, 450, 650, 1250, 0,
        0,
    ];

    #pragma warning restore IDE0055

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int PieceValue(int piece)
    {
        Debug.Assert((uint)piece < 13);

        return SearchTablesPinned.SEEPieceValues[piece];
    }

    /// <summary>
    /// Doesn't handle non-captures, promotions and en-passants
    /// </summary>
#if LYNX_MONO
    [MethodImpl(MethodImplOptions.NoInlining)]
#else
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
    public static bool IsGoodCapture(Position position, Move move, int threshold = 0)
    {
        Debug.Assert(move.CapturedPiece() != (int)Piece.None, "Assert fail", $"{nameof(IsGoodCapture)} doesn't handle non-capture moves");
        Debug.Assert(move.PromotedPiece() == default || move.CapturedPiece() != (int)Piece.None, "Assert fail", $"{nameof(IsGoodCapture)} doesn't handle promotion moves without captures");
        Debug.Assert(!move.IsEnPassant() || move.CapturedPiece() != (int)Piece.None, "Assert fail", $"{nameof(IsGoodCapture)} doesn't handle en-passant moves if they aren't marked as captures too");

        var sideToMove = position.Side;

        var score = PieceValue(move.CapturedPiece()) - threshold;    // Gain() - threshold

        // If taking the opponent's piece without any risk is still negative
        if (score < 0)
        {
            return false;
        }

        var next = move.Piece();
        score -= PieceValue(next);

        // If risking our piece being fully lost and the exchange value is still >= 0
        if (score >= 0)
        {
            return true;
        }

        var targetSquare = move.TargetSquare();

        var occupancy = position.OccupancyBitboards[(int)Side.Both]
            ^ BitboardExtensions.SquareBit(move.SourceSquare())
            ^ BitboardExtensions.SquareBit(targetSquare);

        var queens = position.Queens;
        var bishops = queens | position.Bishops;
        var rooks = queens | position.Rooks;

        var attackers = position.AllAttackersTo(targetSquare, occupancy, rooks, bishops);

        var us = Utils.OppositeSide((int)sideToMove);

        while (true)
        {
            var ourAttackers = attackers & position.OccupancyBitboards[us];

            if (ourAttackers.Empty())
            {
                break;
            }

            var nextPiece = PopLeastValuableAttacker(position, ref occupancy, ourAttackers, us);

            // After removing an attacker, there could be a sliding piece attack
            if ((nextPiece & 0x01) == 0)    // Equivalent to nextPiece % 2 == 0): true for P, B, Q (and p, b, q, should PopLeastValuableAttacker also return black pieces ever gain)
            {
                attackers |= Attacks.BishopAttacks(targetSquare, occupancy) & bishops;
            }

            if (nextPiece == (int)Piece.R || nextPiece == (int)Piece.Q)
            {
                attackers |= Attacks.RookAttacks(targetSquare, occupancy) & rooks;
            }

            // Removing used pieces from attackers
            attackers &= occupancy;

            score = -score - 1 - PieceValue(nextPiece);
            us = Utils.OppositeSide(us);

            if (score >= 0)
            {
                // Our only attacker is our king, but the opponent still has defenders
                if ((nextPiece == (int)Piece.K)
                    && (attackers & position.OccupancyBitboards[us]).NotEmpty())
                {
                    us = Utils.OppositeSide(us);
                }

                break;
            }
        }

        return (int)sideToMove != us;
    }

    /// <summary>
    /// Handles all kinds of moves
    /// </summary>
#if LYNX_MONO
    [MethodImpl(MethodImplOptions.NoInlining)]
#else
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
    public static bool HasPositiveScore(Position position, Move move, int threshold = 0)
    {
        var sideToMove = (int)position.Side;

        var score = Gain(move) - threshold;

        // If taking the opponent's piece without any risk is still negative
        if (score < 0)
        {
            return false;
        }

        var next = move.PromotedPiece() != default
            ? move.PromotedPiece()
            : move.Piece();

        score -= PieceValue(next);

        // If risking our piece being fully lost and the exchange value is still >= 0
        if (score >= 0)
        {
            return true;
        }

        var targetSquare = move.TargetSquare();

        var occupancy = position.OccupancyBitboards[(int)Side.Both]
            ^ BitboardExtensions.SquareBit(move.SourceSquare())
            ^ BitboardExtensions.SquareBit(targetSquare);

        var queens = position.Queens;
        var bishops = queens | position.Bishops;
        var rooks = queens | position.Rooks;

        var attackers = position.AllAttackersTo(targetSquare, occupancy, rooks, bishops);

        var us = Utils.OppositeSide(sideToMove);

        while (true)
        {
            var ourAttackers = attackers & position.OccupancyBitboards[us];

            if (ourAttackers.Empty())
            {
                break;
            }

            var nextPiece = PopLeastValuableAttacker(position, ref occupancy, ourAttackers, us);

            // After removing an attacker, there could be a sliding piece attack
            if ((nextPiece & 0x01) == 0)    // Equivalent to nextPiece % 2 == 0): true for P, B, Q (and p, b, q, should PopLeastValuableAttacker also return black pieces ever gain)
            {
                attackers |= Attacks.BishopAttacks(targetSquare, occupancy) & bishops;
            }

            if (nextPiece == (int)Piece.R || nextPiece == (int)Piece.Q)
            {
                attackers |= Attacks.RookAttacks(targetSquare, occupancy) & rooks;
            }

            // Removing used pieces from attackers
            attackers &= occupancy;

            score = -score - 1 - PieceValue(nextPiece);
            us = Utils.OppositeSide(us);

            if (score >= 0)
            {
                // Our only attacker is our king, but the opponent still has defenders
                if ((nextPiece == (int)Piece.K)
                    && (attackers & position.OccupancyBitboards[us]).NotEmpty())
                {
                    us = Utils.OppositeSide(us);
                }

                break;
            }
        }

        return sideToMove != us;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Gain(Move move)
    {
        if (move.IsCastle())
        {
            return 0;
        }

        if (move.IsEnPassant())
        {
            return PieceValue((int)Piece.P);
        }

        var promotedPiece = move.PromotedPiece();

#pragma warning disable S3358 // Ternary operators should not be nested
        return promotedPiece == default
            ? PieceValue(move.CapturedPiece())
            : PieceValue(promotedPiece) - PieceValue((int)Piece.P) + PieceValue(move.CapturedPiece());
#pragma warning restore S3358 // Ternary operators should not be nested
    }

    /// <summary>
    /// Returns only <see cref="Side.White"/> pieces
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int PopLeastValuableAttacker(Position position, ref Bitboard occupancy, Bitboard attackers, int color)
    {
        var offset = Utils.PieceOffset(color);

        for (int i = 0; i < 6; ++i)
        {
            var board = attackers & position.PieceBitboards[i + offset];

            if (board.NotEmpty())
            {
                occupancy ^= board.LSB();

                return i;
            }
        }

        Debug.Fail($"Unexpected outcome of {nameof(PopLeastValuableAttacker)}: no attacker returned");

        return (int)Piece.Unknown;
    }
}
