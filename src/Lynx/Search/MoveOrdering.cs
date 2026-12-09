using Lynx.Model;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using static Lynx.EvaluationConstants;

namespace Lynx;

public sealed partial class Engine
{
    /// <summary>
    /// Returns the score evaluation of a move
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal unsafe int ScoreMove(Position position, Move move, int ply, Bitboard oppositeSideAttacks, ShortMove bestMoveTTCandidate)
    {
        if ((ShortMove)move == bestMoveTTCandidate)
        {
            return TTMoveScoreValue;
        }

        var promotedPiece = move.PromotedPiece();
        var isPromotion = promotedPiece != default;
        var capturedPiece = move.CapturedPiece();
        var isCapture = capturedPiece != (int)Piece.None;

        if (!isCapture && !isPromotion)
        {
            Debug.Assert((uint)((ply * 2) + 1) < (uint)_killerMoves.Length);

            var thisPlyKillerMoves = _killerMoves.Pointer + (ply * 2);

            // 1st killer move
            if (thisPlyKillerMoves[0] == move)
            {
                return FirstKillerMoveValue;
            }

            // 2nd killer move
            if (thisPlyKillerMoves[1] == move)
            {
                return SecondKillerMoveValue;
            }

            if (ply >= 1)
            {
                // Countermove
                if (CounterMove(ply - 1) == move)
                {
                    return CounterMoveValue;
                }

                var piece = move.Piece();
                var targetSquare = move.TargetSquare();

                // Counter move history
                return BaseMoveScore
                    + QuietHistoryEntry(move, oppositeSideAttacks)
                    + ContinuationHistoryEntry(piece, targetSquare, ply);
            }

            // History move or 0 if not found
            return BaseMoveScore
                + QuietHistoryEntry(move, oppositeSideAttacks);
        }

        // Queen promotion
        if (isPromotion && (promotedPiece == (int)Piece.Q || promotedPiece == (int)Piece.q))
        {
            if (isCapture)
            {
                return QueenPromotionWithCaptureBaseValue + capturedPiece;
            }

            return PromotionMoveScoreValue
                + (SEE.HasPositiveScore(position, move)
                    ? GoodCaptureMoveBaseScoreValue
                    : BadCaptureMoveBaseScoreValue);
        }

        if (isCapture)
        {
            var piece = move.Piece();
            Debug.Assert(capturedPiece != (int)Piece.K && capturedPiece != (int)Piece.k,
                $"{move.UCIString()} capturing king is generated in position {position.FEN(Game.HalfMovesWithoutCaptureOrPawnMove)}");

            var baseCaptureScore = (isPromotion || move.IsEnPassant() || SEE.IsGoodCapture(position, move))
                ? GoodCaptureMoveBaseScoreValue
                : BadCaptureMoveBaseScoreValue;

            return baseCaptureScore
                + SearchTablesPinned.MostValuableVictimLeastValuableAttacker(piece, capturedPiece)
                //+ EvaluationConstants.MVV_PieceValues[capturedPiece]
                + CaptureHistoryEntry(piece, move.TargetSquare(), capturedPiece);
        }

        if (isPromotion)
        {
            return PromotionMoveScoreValue;
        }

        _logger.Warn("Unexpected move while scoring: {Move}", move.UCIString());

        return BaseMoveScore;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal unsafe int ScoreQuietMove(Move move, int ply, Bitboard oppositeSideAttacks, short* ply1ContinuationHistory, short* ply2ContinuationHistory, in LesserAttackers lesserAttackers)
    {
        var score = BaseMoveScore
            + QuietHistoryEntry(move, oppositeSideAttacks)
            + lesserAttackers.Score(move);

        if (ply >= 1)
        {
            var commonContHistIndex = ContinuationHistoryMoveIndex(move.Piece(), move.TargetSquare());

            score += ply1ContinuationHistory[commonContHistIndex] + ply2ContinuationHistory[commonContHistIndex];
        }

        return score;
    }

    /// <summary>
    /// Returns the score evaluation of a move
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int ScoreMoveQSearch(Position position, Move move, ShortMove bestMoveTTCandidate = default)
    {
        if ((ShortMove)move == bestMoveTTCandidate)
        {
            return TTMoveScoreValue;
        }

        var promotedPiece = move.PromotedPiece();
        var isPromotion = promotedPiece != default;
        var capturedPiece = move.CapturedPiece();
        var isCapture = capturedPiece != (int)Piece.None;

        // Queen promotion
        if (isPromotion && (promotedPiece == (int)Piece.Q || promotedPiece == (int)Piece.q))
        {
            if (isCapture)
            {
                return QueenPromotionWithCaptureBaseValue + capturedPiece;
            }

            return PromotionMoveScoreValue
                + (SEE.HasPositiveScore(position, move)
                    ? GoodCaptureMoveBaseScoreValue
                    : BadCaptureMoveBaseScoreValue);
        }

        if (isCapture)
        {
            var baseCaptureScore = (isPromotion || move.IsEnPassant() || SEE.IsGoodCapture(position, move))
                ? GoodCaptureMoveBaseScoreValue
                : BadCaptureMoveBaseScoreValue;

            var piece = move.Piece();
            Debug.Assert(capturedPiece != (int)Piece.K && capturedPiece != (int)Piece.k,
                $"{move.UCIString()} capturing king is generated in position {position.FEN(Game.HalfMovesWithoutCaptureOrPawnMove)}");

            return baseCaptureScore
                + SearchTablesPinned.MostValuableVictimLeastValuableAttacker(piece, capturedPiece)
                //+ EvaluationConstants.MVV_PieceValues[capturedPiece]
                + CaptureHistoryEntry(piece, move.TargetSquare(), capturedPiece);
        }

        if (isPromotion)
        {
            return PromotionMoveScoreValue;
        }

        return BaseMoveScore;
    }

    /// <summary>
    /// Quiet history, continuation history, killers and counter moves
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe void UpdateMoveOrderingHeuristicsOnQuietBetaCutoff(Position position, int depth, int ply, ReadOnlySpan<int> visitedMoves, int visitedMovesCounter, int move, bool isRoot, bool pvNode, ref EvaluationContext evaluationContext)
    {
        var piece = move.Piece();
        var targetSquare = move.TargetSquare();

        // Idea by Alayan in Ethereal: don't update history on low depths
        if (depth >= Configuration.EngineSettings.History_MinDepth || visitedMovesCounter >= Configuration.EngineSettings.History_MinVisitedMoves)
        {
            // 🔍 Quiet history moves
            // Doing this only in beta cutoffs (instead of when eval > alpha) was suggested by Sirius author
            Debug.Assert((uint)depth < (uint)SearchTablesPinned.DepthCount);

            int rawHistoryBonus = SearchTablesPinned.HistoryBonus[depth];
            int rawHistoryMalus = SearchTablesPinned.HistoryMalus[depth];

            var oppositeSideAttacks = evaluationContext.AttacksBySide[Utils.OppositeSide((int)position.Side)];
            Debug.Assert(oppositeSideAttacks.NotEmpty());

            var sourceSquare = move.SourceSquare();
            var isStartSquareAttacked = oppositeSideAttacks.GetBit(sourceSquare) ? 1 : 0;
            var isTargetSquareAttacked = oppositeSideAttacks.GetBit(targetSquare) ? 1 : 0;

            ref var pieceToQuietHistoryEntry = ref PieceToQuietHistoryEntry(piece, targetSquare, isStartSquareAttacked, isTargetSquareAttacked);
            pieceToQuietHistoryEntry = (short)ScoreHistoryMove(pieceToQuietHistoryEntry, rawHistoryBonus);

            ref var butterflyQuietHistoryEntry = ref ButterflyQuietHistoryEntry(sourceSquare, targetSquare, isStartSquareAttacked, isTargetSquareAttacked);
            butterflyQuietHistoryEntry = (short)ScoreHistoryMove(butterflyQuietHistoryEntry, rawHistoryBonus);

            if (!isRoot)
            {
                // 🔍 Continuation history
                UpdateContinuationHistory(piece, targetSquare, ply, rawHistoryBonus);
            }

            ref int visitedMovesBase = ref MemoryMarshal.GetReference(visitedMoves);
            for (int i = 0; i < visitedMovesCounter; ++i)
            {
                var visitedMove = Unsafe.Add(ref visitedMovesBase, i);
                var capturedPiece = visitedMove.CapturedPiece();

                if (capturedPiece == (int)Piece.None)
                {
                    var visitedMovePiece = visitedMove.Piece();
                    var visitedMoveTargetSquare = visitedMove.TargetSquare();

                    // 🔍 Quiet history penalty / malus
                    // When a quiet move fails high, penalize previous visited quiet moves
                    var visitedMoveSourceSquare = visitedMove.SourceSquare();
                    var visitedIsStartSquareAttacked = oppositeSideAttacks.GetBit(visitedMoveSourceSquare) ? 1 : 0;
                    var visitedIsTargetSquareAttacked = oppositeSideAttacks.GetBit(visitedMoveTargetSquare) ? 1 : 0;

                    pieceToQuietHistoryEntry = ref PieceToQuietHistoryEntry(visitedMovePiece, visitedMoveTargetSquare, visitedIsStartSquareAttacked, visitedIsTargetSquareAttacked);
                    pieceToQuietHistoryEntry = (short)ScoreHistoryMove(pieceToQuietHistoryEntry, -rawHistoryMalus);

                    butterflyQuietHistoryEntry = ref ButterflyQuietHistoryEntry(visitedMoveSourceSquare, visitedMoveTargetSquare, visitedIsStartSquareAttacked, visitedIsTargetSquareAttacked);
                    butterflyQuietHistoryEntry = (short)ScoreHistoryMove(butterflyQuietHistoryEntry, -rawHistoryMalus);

                    if (!isRoot)
                    {
                        // 🔍 Continuation history penalty / malus
                        UpdateContinuationHistory(visitedMovePiece, visitedMoveTargetSquare, ply, -rawHistoryMalus);
                    }
                }
            }
        }

        Debug.Assert((uint)((ply * 2) + 1) < (uint)_killerMoves.Length);

        var thisPlyKillerMoves = _killerMoves.Pointer + (ply * 2);
        var firstKillerMove = thisPlyKillerMoves[0];

        if (move.PromotedPiece() == default && move != firstKillerMove)
        {
            // 🔍 Killer moves
            if (move != thisPlyKillerMoves[1])
            {
                thisPlyKillerMoves[1] = firstKillerMove;
            }

            thisPlyKillerMoves[0] = move;

            if (!isRoot && (depth >= Configuration.EngineSettings.CounterMoves_MinDepth || pvNode))
            {
                // 🔍 Countermoves - fails to fix the bug and remove killer moves condition, see  https://github.com/lynx-chess/Lynx/pull/944
                ref var counterMove = ref CounterMove(ply - 1);
                counterMove = move;
            }
        }
    }

    /// <summary>
    /// Capture history
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe void UpdateMoveOrderingHeuristicsOnCaptureBetaCutoff(int depth, ReadOnlySpan<int> visitedMoves, int visitedMovesCounter, int move)
    {
        Debug.Assert((uint)depth < (uint)SearchTablesPinned.DepthCount);

        var rawHistoryBonus = SearchTablesPinned.HistoryBonus[depth];
        var rawHistoryMalus = SearchTablesPinned.HistoryMalus[depth];

        ref var captureHistoryEntry = ref CaptureHistoryEntry(move.Piece(), move.TargetSquare(), move.CapturedPiece());
        captureHistoryEntry = (short)ScoreHistoryMove(captureHistoryEntry, rawHistoryBonus);

        // 🔍 Capture history penalty/malus
        // When a capture fails high, penalize previous visited captures
        ref int visitedMovesBase = ref MemoryMarshal.GetReference(visitedMoves);
        for (int i = 0; i < visitedMovesCounter; ++i)
        {
            var visitedMove = Unsafe.Add(ref visitedMovesBase, i);
            var capturedPiece = visitedMove.CapturedPiece();

            if (capturedPiece != (int)Piece.None)
            {
                ref var captureHistoryVisitedMove = ref CaptureHistoryEntry(visitedMove.Piece(), visitedMove.TargetSquare(), capturedPiece);
                captureHistoryVisitedMove = (short)ScoreHistoryMove(captureHistoryVisitedMove, -rawHistoryMalus);
            }
        }
    }

    /// <summary>
    /// Soft caps history score
    /// Formula taken from EP discord, https://discord.com/channels/1132289356011405342/1132289356447625298/1141102105847922839
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ScoreHistoryMove(int score, int rawHistoryBonus)
    {
        return score + rawHistoryBonus - (score * Math.Abs(rawHistoryBonus) / Configuration.EngineSettings.History_MaxMoveValue);
    }
}
