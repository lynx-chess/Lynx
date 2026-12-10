using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Lynx.EvaluationConstants;
using static Lynx.EvaluationPSQTs;

namespace Lynx.Model;

public unsafe partial class Position
{
    /// <summary>
    /// Evaluates material and position in a NegaMax style.
    /// That is, positive scores always favour playing <see cref="_side"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (int Score, int Phase) StaticEvaluation()
    {
        int packedScore = 0;
        int gamePhase = 0;

        if (IsIncrementalEval)
        {
            packedScore = IncrementalEvalAccumulator;
            gamePhase = IncrementalPhaseAccumulator;
        }
        else
        {
            IncrementalEvalAccumulator = 0;
            IncrementalPhaseAccumulator = 0;

            for (int pieceIndex = (int)Piece.P; pieceIndex <= (int)Piece.k; ++pieceIndex)
            {
                // Bitboard copy that we 'empty'
                var bitboard = PieceBitboards[pieceIndex];

                while (bitboard.NotEmpty())
                {
                    bitboard = bitboard.WithoutLS1B(out var pieceSquareIndex);

                    IncrementalEvalAccumulator += PSQT(pieceIndex, pieceSquareIndex);

                    IncrementalPhaseAccumulator += TunableEvalParameters.GamePhaseByPiece[pieceIndex];
                }
            }

            packedScore += IncrementalEvalAccumulator;
            gamePhase += IncrementalPhaseAccumulator;
            IsIncrementalEval = true;
        }

        if (gamePhase > MaxPhase)    // Early promotions
        {
            gamePhase = MaxPhase;
        }

        int endGamePhase = MaxPhase - gamePhase;

        var middleGameScore = Utils.UnpackMG(packedScore);
        var endGameScore = Utils.UnpackEG(packedScore);
        var eval = ((middleGameScore * gamePhase) + (endGameScore * endGamePhase)) / MaxPhase;

        eval = Math.Clamp(eval, MinStaticEval, MaxStaticEval);

        var sideEval = _side == Side.White
            ? eval
            : -eval;

        return (sideEval, gamePhase);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Phase()
    {
        int gamePhase =
             ((PieceBitboards[(int)Piece.N] | PieceBitboards[(int)Piece.n]).CountBits() * TunableEvalParameters.GamePhaseByPiece[(int)Piece.N])
            + ((PieceBitboards[(int)Piece.B] | PieceBitboards[(int)Piece.b]).CountBits() * TunableEvalParameters.GamePhaseByPiece[(int)Piece.B])
            + ((PieceBitboards[(int)Piece.R] | PieceBitboards[(int)Piece.r]).CountBits() * TunableEvalParameters.GamePhaseByPiece[(int)Piece.R])
            + ((PieceBitboards[(int)Piece.Q] | PieceBitboards[(int)Piece.q]).CountBits() * TunableEvalParameters.GamePhaseByPiece[(int)Piece.Q]);

        if (gamePhase > MaxPhase)    // Early promotions
        {
            gamePhase = MaxPhase;
        }

        return gamePhase;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int PhaseFromScratch()
    {
        ref var phaseByPiece = ref MemoryMarshal.GetReference(GamePhaseByPiece);

        return (Knights.CountBits() * Unsafe.Add(ref phaseByPiece, (int)Piece.N))
            + (Bishops.CountBits() * Unsafe.Add(ref phaseByPiece, (int)Piece.B))
            + (Rooks.CountBits() * Unsafe.Add(ref phaseByPiece, (int)Piece.R))
            + (Queens.CountBits() * Unsafe.Add(ref phaseByPiece, (int)Piece.Q));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int TaperedEvaluation(int taperedEvaluationTerm, int phase)
    {
        return ((Utils.UnpackMG(taperedEvaluationTerm) * phase) + (Utils.UnpackEG(taperedEvaluationTerm) * (24 - phase))) / 24;
    }

    /// <summary>
    /// Assuming a current position has no legal moves (<see cref="AllPossibleMoves"/> doesn't produce any <see cref="IsValid"/> position),
    /// this method determines if a position is a result of either a loss by checkmate or a draw by stalemate.
    /// NegaMax style
    /// </summary>
    /// <param name="ply">Modulates the output, favouring positions with lower ply (i.e. Checkmate in less moves)</param>
    /// <returns>At least <see cref="CheckMateEvaluation"/> if Position.Side lost (more extreme values when <paramref name="ply"/> increases)
    /// or 0 if Position.Side was stalemated</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int EvaluateFinalPosition(int ply, bool isInCheck)
    {
        if (isInCheck)
        {
            return MatedScore(ply);
        }

        return EvaluationConstants.DrawScore;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MatedScore(int ply) => -CheckMateBaseEvaluation + ply;

    public void CalculateThreats(ref EvaluationContext evaluationContext)
    {
        var occupancy = OccupancyBitboards[(int)Side.Both];

        for (int pieceIndex = (int)Piece.P; pieceIndex <= (int)Piece.K; ++pieceIndex)
        {
            var board = PieceBitboards[pieceIndex];

            ref var existingAttacks = ref evaluationContext.Attacks[pieceIndex];
            while (board.NotEmpty())
            {
                board = board.WithoutLS1B(out var square);
                existingAttacks |= MoveGenerator.PieceAttacks(pieceIndex, square, occupancy);
            }

            evaluationContext.AttacksBySide[(int)Side.White] |= existingAttacks;
        }

        for (int pieceIndex = (int)Piece.p; pieceIndex <= (int)Piece.k; ++pieceIndex)
        {
            var board = PieceBitboards[pieceIndex];

            ref var existingAttacks = ref evaluationContext.Attacks[pieceIndex];
            while (board.NotEmpty())
            {
                board = board.WithoutLS1B(out var square);
                existingAttacks |= MoveGenerator.PieceAttacks(pieceIndex, square, occupancy);
            }

            evaluationContext.AttacksBySide[(int)Side.Black] |= existingAttacks;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Bitboard OppositeSideAttacks()
    {
        Bitboard oppositeSideAttacks = 0;

        var occupancy = OccupancyBitboards[(int)Side.Both];

        var oppositeSideOffset = Utils.PieceOffset(Utils.OppositeSide((int)_side));

        for (int pieceIndex = (int)Piece.P + oppositeSideOffset; pieceIndex <= (int)Piece.K + oppositeSideOffset; ++pieceIndex)
        {
            var board = PieceBitboards[pieceIndex];

            while (board.NotEmpty())
            {
                board = board.WithoutLS1B(out var square);
                oppositeSideAttacks |= MoveGenerator.PieceAttacks(pieceIndex, square, occupancy);
            }
        }

        return oppositeSideAttacks;
    }
}
