using Lynx.Model;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Text;

namespace Lynx;

public sealed partial class Engine
{
#pragma warning disable RCS1226 // Add paragraph to documentation comment
#pragma warning disable RCS1243 // Duplicate word in a comment
    /// <summary>
    /// When asked to copy an incomplete PV one level ahead, clears the rest of the PV Table+
    /// PV Table at depth 3
    /// Copying 60 moves
    /// src: 250, tgt: 190
    ///  0   Qxb2   Qxb2   h4     a8     a8     a8     a8     a8
    ///  64         b1=Q   exf6   Kxf6   a8     a8     a8     a8
    ///  127               a8     b1=Q   Qxb1   Qxb1   a8     a8
    ///  189                      Qxb1   Qxb1   Qxb1   a8     a8
    ///  250                             a8     Qxb1   a8     a8
    ///  310                                    a8     a8     a8
    ///
    /// PV Table at depth 3
    ///  0   Qxb2   Qxb2   h4     a8     a8     a8     a8     a8
    ///  64         b1=Q   exf6   Kxf6   a8     a8     a8     a8
    ///  127               a8     b1=Q   Qxb1   Qxb1   a8     a8
    ///  189                      Qxb1   a8     a8     a8     a8
    ///  250                             a8     a8     a8     a8
    ///  310                                    a8     a8     a8
    /// </summary>
#pragma warning restore RCS1243 // Duplicate word in a comment
#pragma warning restore RCS1226 // Add paragraph to documentation comment
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe void CopyPVTableMoves(int target, int source, int moveCountToCopy)
    {
        var pvTable = _pVTable.Array;

        Debug.Assert((uint)source < (uint)pvTable.Length);

        if (_pVTable.Pointer[source] == default)
        {
            Array.Clear(pvTable, target, pvTable.Length - target);
            return;
        }

        //PrintPvTable(target: target, source: source, movesToCopy: moveCountToCopy);
        Array.Copy(pvTable, source, pvTable, target, moveCountToCopy);
        //PrintPvTable();
    }

    /// <summary>
    /// [12][64][2][2]
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe ref short PieceToQuietHistoryEntry(int piece, int targetSquare, int isStartSquareAttacked, int isTargetSquareAttacked)
    {
        const int pieceOffset = 64 * 2 * 2;
        const int targetSquareOffset = 2 * 2;
        const int startSquareAttackedOffset = 2;

        var index = (piece * pieceOffset)
            + (targetSquare * targetSquareOffset)
            + (isStartSquareAttacked * startSquareAttackedOffset)
            + isTargetSquareAttacked;

        return ref _pieceToQuietHistory.Pointer[index];
    }

    /// <summary>
    /// [64][64][2][2]
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe ref short ButterflyQuietHistoryEntry(int sourceSquare, int targetSquare, int isStartSquareAttacked, int isTargetSquareAttacked)
    {
        const int sourceSquareOffset = 64 * 2 * 2;
        const int targetSquareOffset = 2 * 2;
        const int startSquareAttackedOffset = 2;

        var index = (sourceSquare * sourceSquareOffset)
            + (targetSquare * targetSquareOffset)
            + (isStartSquareAttacked * startSquareAttackedOffset)
            + isTargetSquareAttacked;

        return ref _butterflyQuietHistory.Pointer[index];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private short QuietHistoryEntry(Move move, Bitboard oppositeSideAttacks)
    {
        var sourceSquare = move.SourceSquare();
        var targetSquare = move.TargetSquare();
        Debug.Assert(oppositeSideAttacks.NotEmpty());

        var isStartSquareAttacked = oppositeSideAttacks.GetBit(sourceSquare) ? 1 : 0;
        var isTargetSquareAttacked = oppositeSideAttacks.GetBit(targetSquare) ? 1 : 0;

        var pieceToHistory = PieceToQuietHistoryEntry(move.Piece(), targetSquare, isStartSquareAttacked, isTargetSquareAttacked);
        var butterflyHistory = ButterflyQuietHistoryEntry(sourceSquare, targetSquare, isStartSquareAttacked, isTargetSquareAttacked);

        return (short)((pieceToHistory + butterflyHistory) / 2);
    }

    /// <summary>
    /// [12][64][12]
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe ref short CaptureHistoryEntry(int piece, int targetSquare, int capturedPiece)
    {
        const int pieceOffset = 64 * 12;
        const int targetSquareOffset = 12;

        var index = (piece * pieceOffset)
            + (targetSquare * targetSquareOffset)
            + capturedPiece;

        Debug.Assert(index < _captureHistory.Length);

        return ref _captureHistory.Pointer[index];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe void PrefetchPawnEvalEntry(Position position)
    {
        if (Sse.IsSupported)
        {
            // _pawnEvalTable is pinned
#pragma warning disable SCA1020 // Do not use a member of an unmarked generic with a non-copyable type - Unsafe.AsPointer doesn't read the value
            var pawnEvalTable = (PawnTableElement*)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_pawnEvalTable));
#pragma warning restore SCA1020 // Do not use a member of an unmarked generic with a non-copyable type

            Sse.Prefetch0(pawnEvalTable + (position.KingPawnUniqueIdentifier & Constants.KingPawnHashMask));
        }
    }

    /// <summary>
    /// [12][64][12][64]
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe int ContinuationHistoryEntry(int piece, int targetSquare, int ply)
    {
        var commonIndex = ContinuationHistoryMoveIndex(piece, targetSquare);

        // Since ContinuationHistoryPlyCount is used for stack indexing, there's never an overflow here
        // Counter move history (continuation history, ply - 1)
        var ply1Move = Game.ReadMoveFromStack(ply - 1);
        var ply1Index = commonIndex + ContinuationHistoryPreviousMoveIndex(ply1Move);
        Debug.Assert(ply1Index < _continuationHistory.Length);

        // Follow-up history (continuation history, ply - 2)
        var ply2Move = Game.ReadMoveFromStack(ply - 2);
        var ply2Index = commonIndex + ContinuationHistoryPreviousMoveIndex(ply2Move);
        Debug.Assert(ply2Index < _continuationHistory.Length);

        return _continuationHistory.Pointer[ply1Index] + _continuationHistory.Pointer[ply2Index];
    }

    /// <summary>
    /// <see cref="_continuationHistory"/> shifted to the entries that follow the move stored in the stack at <paramref name="ply"/>,
    /// to be indexed with <see cref="ContinuationHistoryMoveIndex(int, int)"/>
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal unsafe short* ContinuationHistoryForPreviousMove(int ply)
    {
        // Since ContinuationHistoryPlyCount is used for stack indexing, there's never an overflow here
        return _continuationHistory.Pointer + ContinuationHistoryPreviousMoveIndex(Game.ReadMoveFromStack(ply));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ContinuationHistoryMoveIndex(int piece, int targetSquare)
    {
        const int pieceOffset = 64;

        return (piece * pieceOffset)
            + targetSquare;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ContinuationHistoryPreviousMoveIndex(Move previousMove)
    {
        const int previousMovePieceOffset = 64 * 12 * 64;
        const int previousMoveTargetSquareOffset = 12 * 64;
        //const int previousMovePieceOffset = 64; // Used in ContinuationHistoryMoveIndex

        return (previousMove.Piece() * previousMovePieceOffset)
            + (previousMove.TargetSquare() * previousMoveTargetSquareOffset);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe void UpdateContinuationHistory(int piece, int targetSquare, int ply, int rawHistoryBonus)
    {
        var commonIndex = ContinuationHistoryMoveIndex(piece, targetSquare);

        // Since ContinuationHistoryPlyCount is used for stack indexing, there's never an overflow here
        if (ply >= 1)
        {
            // Counter move history (continuation history, ply - 1)
            var ply1Move = Game.ReadMoveFromStack(ply - 1);
            var ply1Index = commonIndex + ContinuationHistoryPreviousMoveIndex(ply1Move);
            Debug.Assert(ply1Index < _continuationHistory.Length);

            ref var contHist1 = ref _continuationHistory.Pointer[ply1Index];
            contHist1 = (short)ScoreHistoryMove(contHist1, rawHistoryBonus);

            if (ply >= 2)
            {
                // Follow-up history (continuation history, ply - 2)
                var ply2Move = Game.ReadMoveFromStack(ply - 2);
                var ply2Index = commonIndex + ContinuationHistoryPreviousMoveIndex(ply2Move);
                Debug.Assert(ply2Index < _continuationHistory.Length);

                ref var contHist2 = ref _continuationHistory.Pointer[ply2Index];
                contHist2 = (short)ScoreHistoryMove(contHist2, rawHistoryBonus);
            }
        }
    }

    /// <summary>
    /// [12][64]
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe ref Move CounterMove(int ply)
    {
        const int sourceSquareOffset = 64;

        var previousMove = Game.ReadMoveFromStack(ply);

        var index = (previousMove.Piece() * sourceSquareOffset)
            + previousMove.TargetSquare();

        Debug.Assert(index < _counterMoves.Length);

        return ref _counterMoves.Pointer[index];
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe void UpdateCorrectionHistory(Position position, int evaluationDelta, int depth)
    {
        var side = (ulong)position.Side;
        var oppositeSide = Utils.OppositeSide((int)side);

        var scaledBonus = evaluationDelta * EvaluationConstants.CorrectionHistoryScale;
        var weight = 2 * Math.Min(16, depth + 1);

        var kingsHash = ZobristTable.PieceHash(position.WhiteKingSquare, (int)Piece.K)
            ^ ZobristTable.PieceHash(position.BlackKingSquare, (int)Piece.k);

        // Pawn correction history
        var pawnHash = position.KingPawnUniqueIdentifier ^ kingsHash;   // Remove kings hash
        var pawnIndex = pawnHash & Constants.PawnCorrHistoryHashMask;
        var pawnCorrHistIndex = (2 * pawnIndex) + side;
        Debug.Assert(pawnCorrHistIndex < (ulong)_pawnCorrHistory.Length);

        ref var pawnCorrHistEntry = ref _pawnCorrHistory.Pointer[pawnCorrHistIndex];
        pawnCorrHistEntry = UpdateCorrectionHistory(pawnCorrHistEntry, scaledBonus, weight);

        // Non-pawn correction history - side to move
        var nonPawnSTMIndex = position.NonPawnHash[side] & Constants.NonPawnCorrHistoryHashMask;

        var nonPawnCorrHistSTMIndex =
            (nonPawnSTMIndex * 2 * 2)
            + (side * 2)
            + side;

        Debug.Assert(nonPawnCorrHistSTMIndex < (ulong)_nonPawnCorrHistory.Length);

        ref var nonPawnSTMCorrHistEntry = ref _nonPawnCorrHistory.Pointer[nonPawnCorrHistSTMIndex];
        nonPawnSTMCorrHistEntry = UpdateCorrectionHistory(nonPawnSTMCorrHistEntry, scaledBonus, weight);

        // Non-pawn correction history - not side to move
        var nonPawnNoSTMIndex = position.NonPawnHash[oppositeSide] & Constants.NonPawnCorrHistoryHashMask;

        var nonPawnNoSTMCorrHistIndex = (nonPawnNoSTMIndex * 2 * 2)
            + (side * 2)
            + (ulong)oppositeSide;

        Debug.Assert(nonPawnNoSTMCorrHistIndex < (ulong)_nonPawnCorrHistory.Length);

        ref var nonPawnNoSTMCorrHistEntry = ref _nonPawnCorrHistory.Pointer[nonPawnNoSTMCorrHistIndex];

        nonPawnNoSTMCorrHistEntry = UpdateCorrectionHistory(nonPawnNoSTMCorrHistEntry, scaledBonus, weight);

        // Minor correction history
        var minorHash = position.MinorHash ^ kingsHash;     // Add kings hash
        var minorIndex = minorHash & Constants.MinorCorrHistoryHashMask;
        var minorCorrHistIndex = (2 * minorIndex) + side;
        Debug.Assert(minorCorrHistIndex < (ulong)_minorCorrHistory.Length);

        ref var minorCorrHistEntry = ref _minorCorrHistory.Pointer[minorCorrHistIndex];
        minorCorrHistEntry = UpdateCorrectionHistory(minorCorrHistEntry, scaledBonus, weight);

        // Major correction history
        var majorHash = position.MajorHash ^ kingsHash;     // Add kings hash
        var majorIndex = majorHash & Constants.MajorCorrHistoryHashMask;
        var majorCorrHistIndex = (2 * majorIndex) + side;
        Debug.Assert(majorCorrHistIndex < (ulong)_majorCorrHistory.Length);

        ref var majorCorrHistEntry = ref _majorCorrHistory.Pointer[majorCorrHistIndex];
        majorCorrHistEntry = UpdateCorrectionHistory(majorCorrHistEntry, scaledBonus, weight);

        // Material correction history
        var materialHash = position.MaterialHash();
        var materialIndex = materialHash & Constants.MaterialCorrHistoryHashMask;
        var materialCorrHistIndex = (2 * materialIndex) + side;
        Debug.Assert(materialCorrHistIndex < (ulong)_materialCorrHistory.Length);

        ref var materialCorrHistEntry = ref _materialCorrHistory.Pointer[materialCorrHistIndex];
        materialCorrHistEntry = UpdateCorrectionHistory(materialCorrHistEntry, scaledBonus, weight);

        // Continuation correction history
        var previousPositionHash = Game.PreviousPositionHash(1);
        if (previousPositionHash != 0)
        {
            var continuationIndex = position.UniqueIdentifier ^ previousPositionHash;
            var continuationCorrHistIndex = (int)(continuationIndex & Constants.ContinuationCorrHistoryHashMask);

            Debug.Assert(continuationCorrHistIndex < _continuationCorrHistory.Length);

            ref var continuationCorrHist = ref _continuationCorrHistory.Pointer[continuationCorrHistIndex];
            continuationCorrHist = UpdateCorrectionHistory(continuationCorrHist, scaledBonus, weight);
        }

        var previousPreviousPositionHash = Game.PreviousPositionHash(2);
        if (previousPreviousPositionHash != 0)
        {
            var continuationIndex = position.UniqueIdentifier ^ previousPreviousPositionHash;
            var continuationCorrHistIndex = (int)(continuationIndex & Constants.ContinuationCorrHistoryHashMask);

            Debug.Assert(continuationCorrHistIndex < _continuationCorrHistory.Length);

            ref var continuationCorrHist = ref _continuationCorrHistory.Pointer[continuationCorrHistIndex];
            continuationCorrHist = UpdateCorrectionHistory(continuationCorrHist, scaledBonus, weight);
        }

        var previous4PositionsHash = Game.PreviousPositionHash(4);
        if (previous4PositionsHash != 0)
        {
            var continuationIndex = position.UniqueIdentifier ^ previous4PositionsHash;
            var continuationCorrHistIndex = (int)(continuationIndex & Constants.ContinuationCorrHistoryHashMask);

            Debug.Assert(continuationCorrHistIndex < _continuationCorrHistory.Length);

            ref var continuationCorrHist = ref _continuationCorrHistory.Pointer[continuationCorrHistIndex];
            continuationCorrHist = UpdateCorrectionHistory(continuationCorrHist, scaledBonus, weight);
        }

        // Common update logic
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static short UpdateCorrectionHistory(short previousCorrectedScore, int scaledBonus, int weight)
        {
            const int weightScale = 256;
            var maxIncrement = Configuration.EngineSettings.CorrHistory_MaxRawBonus;
            var maxVal = Configuration.EngineSettings.CorrHistory_MaxValue;

            int weightedEval =
                ((previousCorrectedScore * (weightScale - weight))
                    + (scaledBonus * weight))
                / weightScale;

            weightedEval = Math.Clamp(weightedEval, previousCorrectedScore - maxIncrement, previousCorrectedScore + maxIncrement);

            return (short)Math.Clamp(weightedEval, -maxVal, +maxVal);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe int CorrectStaticEvaluation(Position position, int staticEvaluation)
    {
        var side = (ulong)position.Side;
        var oppositeSide = Utils.OppositeSide((int)side);

        var kingsHash = ZobristTable.PieceHash(position.WhiteKingSquare, (int)Piece.K)
            ^ ZobristTable.PieceHash(position.BlackKingSquare, (int)Piece.k);

        // Pawn correction history
        var pawnHash = position.KingPawnUniqueIdentifier ^ kingsHash;   // Remove kings hash
        var pawnIndex = pawnHash & Constants.PawnCorrHistoryHashMask;
        var pawnCorrHistIndex = (2 * pawnIndex) + side;
        Debug.Assert(pawnCorrHistIndex < (ulong)_pawnCorrHistory.Length);

        var pawnCorrHist = _pawnCorrHistory.Pointer[pawnCorrHistIndex];

        // Non-pawn correction history - side to move
        var nonPawnSTMoveIndex = position.NonPawnHash[side] & Constants.NonPawnCorrHistoryHashMask;

        var nonPawnSTMoveCorrHistIndex = (nonPawnSTMoveIndex * 2 * 2)
            + (side * 2)
            + side;

        Debug.Assert(nonPawnSTMoveCorrHistIndex < (ulong)_nonPawnCorrHistory.Length);

        var nonPawnSTMCorrHist = _nonPawnCorrHistory.Pointer[nonPawnSTMoveCorrHistIndex];

        // Non-pawn correction history - not side to move
        var nonPawnNoSTMIndex = position.NonPawnHash[oppositeSide] & Constants.NonPawnCorrHistoryHashMask;

        var nonPawnNoSTMCorrHistIndex = (nonPawnNoSTMIndex * 2 * 2)
            + (side * 2)
            + (ulong)oppositeSide;

        Debug.Assert(nonPawnNoSTMCorrHistIndex < (ulong)_nonPawnCorrHistory.Length);

        var nonPawnNoSTMCorrHist = _nonPawnCorrHistory.Pointer[nonPawnNoSTMCorrHistIndex];

        // Minor correction history - Sirius author original idea
        var minorHash = position.MinorHash ^ kingsHash;     // Add kings hash
        var minorIndex = minorHash & Constants.MinorCorrHistoryHashMask;
        var minorCorrHistIndex = (2 * minorIndex) + side;
        Debug.Assert(minorCorrHistIndex < (ulong)_minorCorrHistory.Length);

        var minorCorrHist = _minorCorrHistory.Pointer[minorCorrHistIndex];

        // Major correction history - Sirius author original idea
        var majorHash = position.MajorHash ^ kingsHash;     // Add kings hash
        var majorIndex = majorHash & Constants.MajorCorrHistoryHashMask;
        var majorCorrHistIndex = (2 * majorIndex) + side;
        Debug.Assert(majorCorrHistIndex < (ulong)_majorCorrHistory.Length);

        var majorCorrHist = _majorCorrHistory.Pointer[majorCorrHistIndex];

        // Material correction history - Caissa author original idea
        var materialHash = position.MaterialHash();
        var materialIndex = materialHash & Constants.MaterialCorrHistoryHashMask;
        var materialCorrHistIndex = (2 * materialIndex) + side;
        Debug.Assert(materialCorrHistIndex < (ulong)_materialCorrHistory.Length);

        var materialCorrHist = _materialCorrHistory.Pointer[materialCorrHistIndex];

        // Continuation correction history - Motor author original idea
        int continuationCorrHist = 0;
        int continuationCorrHist2 = 0;
        int continuationCorrHist4 = 0;

        var previousPositionHash = Game.PreviousPositionHash(1);
        if (previousPositionHash != 0)
        {
            var continuationIndex = position.UniqueIdentifier ^ previousPositionHash;
            var continuationCorrHistIndex = (int)(continuationIndex & Constants.ContinuationCorrHistoryHashMask);

            Debug.Assert(continuationCorrHistIndex < _continuationCorrHistory.Length);

            continuationCorrHist = _continuationCorrHistory.Pointer[continuationCorrHistIndex];
        }

        var previousPreviousPositionHash = Game.PreviousPositionHash(2);
        if (previousPreviousPositionHash != 0)
        {
            var continuationIndex = position.UniqueIdentifier ^ previousPreviousPositionHash;
            var continuationCorrHistIndex = (int)(continuationIndex & Constants.ContinuationCorrHistoryHashMask);

            Debug.Assert(continuationCorrHistIndex < _continuationCorrHistory.Length);

            continuationCorrHist2 = _continuationCorrHistory.Pointer[continuationCorrHistIndex];
        }

        var previous4PositionsHash = Game.PreviousPositionHash(4);
        if (previous4PositionsHash != 0)
        {
            var continuationIndex = position.UniqueIdentifier ^ previous4PositionsHash;
            var continuationCorrHistIndex = (int)(continuationIndex & Constants.ContinuationCorrHistoryHashMask);

            Debug.Assert(continuationCorrHistIndex < _continuationCorrHistory.Length);

            continuationCorrHist4 = _continuationCorrHistory.Pointer[continuationCorrHistIndex];
        }

        // Correction aggregation
        var correction = (pawnCorrHist * Configuration.EngineSettings.CorrHistoryWeight_Pawn)
            + (nonPawnSTMCorrHist * Configuration.EngineSettings.CorrHistoryWeight_NonPawnSTM)
            + (nonPawnNoSTMCorrHist * Configuration.EngineSettings.CorrHistoryWeight_NonPawnNoSTM)
            + (minorCorrHist * Configuration.EngineSettings.CorrHistoryWeight_Minor)
            + (majorCorrHist * Configuration.EngineSettings.CorrHistoryWeight_Major)
            + (materialCorrHist * Configuration.EngineSettings.CorrHistoryWeight_Material)
            + (continuationCorrHist * Configuration.EngineSettings.CorrHistoryWeight_Continuation1)
            + (continuationCorrHist2 * Configuration.EngineSettings.CorrHistoryWeight_Continuation2)
            + (continuationCorrHist4 * Configuration.EngineSettings.CorrHistoryWeight_Continuation4);

        var correctStaticEval = staticEvaluation + (correction / (EvaluationConstants.CorrectionHistoryScale * EvaluationConstants.CorrHistScaleFactor));

        return Math.Clamp(correctStaticEval, EvaluationConstants.MinStaticEval, EvaluationConstants.MaxStaticEval);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void UpdateMoveNodeCount(Move move, ulong nodesToAdd)
    {
        _moveNodeCount[move.Piece()][move.TargetSquare()] += nodesToAdd;
    }

    /// <summary>
    /// See HistoryAging_Vectorization_Benchmark.cs to justify this impl.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe void AgeQuietHistory()
    {
        // Since history arrays are pinned arrays
        // These are no-op pinning as it does not influence the GC compaction
        // https://tooslowexception.com/pinned-object-heap-in-net-5/
        fixed (short* histPtr = _pieceToQuietHistory.Array)
        {
            for (int i = 0; i < PieceToQuietHistoryLength; i += 4)
            {
                short* start = histPtr + i;

                short* h2 = start + 1;
                short* h3 = start + 2;
                short* h4 = start + 3;

                int tmp1 = *start * 3;
                int tmp2 = *h2 * 3;
                int tmp3 = *h3 * 3;
                int tmp4 = *h4 * 3;

                *start = (short)(tmp1 / 4);
                *h2 = (short)(tmp2 / 4);
                *h3 = (short)(tmp3 / 4);
                *h4 = (short)(tmp4 / 4);
            }
        }

        fixed (short* histPtr = _butterflyQuietHistory.Array)
        {
            for (int i = 0; i < ButterflyHistoryLength; i += 4)
            {
                short* start = histPtr + i;

                short* h2 = start + 1;
                short* h3 = start + 2;
                short* h4 = start + 3;

                int tmp1 = *start * 3;
                int tmp2 = *h2 * 3;
                int tmp3 = *h3 * 3;
                int tmp4 = *h4 * 3;

                *start = (short)(tmp1 / 4);
                *h2 = (short)(tmp2 / 4);
                *h3 = (short)(tmp3 / 4);
                *h4 = (short)(tmp4 / 4);
            }
        }
    }

    #region Debugging

#pragma warning disable S125 // Sections of code should not be commented out
#pragma warning disable S1199 // Nested code blocks should not be used

    [Conditional("DEBUG")]
    private unsafe void ValidatePVTable()
    {
        var position = Game.CurrentPosition;
        for (int i = 0; i < PVTable.Indexes[1]; ++i)
        {
            if (_pVTable.Pointer[i] == default)
            {
                for (int j = i + 1; j < PVTable.Indexes[1]; ++j)
                {
                    Utils.Assert(_pVTable.Pointer[j] == default, $"Not expecting a move in _pvTable[{j}]");
                }
                break;
            }

            var move = _pVTable.Pointer[i];
            TryParseMove(position, i, move);

#pragma warning disable CA2000, IDISP001 // Dispose objects before losing scope - disposing it fixes the existing logic, and this is a debug-only method anyway
            var newPosition = new Position(position);
#pragma warning restore CA2000 // Dispose objects before losing scope
            newPosition.MakeMove(move);
            if (!newPosition.WasProduceByAValidMove())
            {
                throw new LynxException($"Invalid position after move {move.UCIString()} from position {position.FEN(Game.HalfMovesWithoutCaptureOrPawnMove)}");
            }
#pragma warning disable IDISP003 // Dispose previous before re-assigning - debug method
            position = newPosition;
#pragma warning restore IDISP003 // Dispose previous before re-assigning
        }

        static void TryParseMove(Position position, int i, int move)
        {
            Span<Move> movePool = stackalloc Move[Constants.MaxNumberOfPseudolegalMovesInAPosition];

            Span<Bitboard> buffer = stackalloc Bitboard[EvaluationContext.RequiredBufferSize];
            var evaluationContext = new EvaluationContext(buffer);

            var oppositeSideAttacks = evaluationContext.AttacksBySide[Utils.OppositeSide((int)position.Side)];

            if (!MoveExtensions.TryParseFromUCIString(
               move.UCIString(),
               MoveGenerator.GenerateAllMoves(position, movePool, oppositeSideAttacks),
               out _))
            {
                var message = $"Unexpected PV move {i}: {move.UCIString()} from position {position.FEN()}";
                _logger.Error(message);
                throw new LynxException(message);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal unsafe Move GetKillerMove(int ply, int index)
    {
        Debug.Assert((uint)((ply * 2) + index) < (uint)_killerMoves.Length);

        return _killerMoves.Pointer[(ply * 2) + index];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Move GetCounterMove(int ply)
    {
        return CounterMove(ply - 1);
    }

    [Conditional("DEBUG")]
    private static void PrintPreMove(Position position, int plies, Move move, bool isQuiescence = false)
    {
        if (_logger.IsTraceEnabled)
        {
            var sb = new StringBuilder();
            for (int i = 0; i <= plies; ++i)
            {
                sb.Append("\t\t");
            }
            string depthStr = sb.ToString();

            //if (plies < Configuration.Parameters.Depth - 1)
            {
                //Console.WriteLine($"{Environment.NewLine}{depthStr}{move} ({position.Side}, {depth})");
#pragma warning disable CS0618 // Type or member is obsolete
                _logger.Trace($"{Environment.NewLine}{depthStr}{(isQuiescence ? "[Qui] " : "")}{move.ToEPDString(position)} ({position.Side}, {plies})");
#pragma warning restore CS0618 // Type or member is obsolete
            }
        }
    }

    [Conditional("DEBUG")]
    private static void PrintMove(Position position, int plies, Move move, int evaluation, bool isQuiescence = false, bool prune = false)
    {
        if (_logger.IsTraceEnabled)
        {
            var sb = new StringBuilder();
            for (int i = 0; i <= plies; ++i)
            {
                sb.Append("\t\t");
            }
            string depthStr = sb.ToString();

            //Console.ForegroundColor = depth switch
            //{
            //    0 => ConsoleColor.Red,
            //    1 => ConsoleColor.Blue,
            //    2 => ConsoleColor.Green,
            //    3 => ConsoleColor.White,
            //    _ => ConsoleColor.White
            //};
            //Console.WriteLine($"{depthStr}{move} ({position.Side}, {depthLeft}) | {evaluation}");
            //Console.WriteLine($"{depthStr}{move} | {evaluation}");

#pragma warning disable CS0618 // Type or member is obsolete
            _logger.Trace($"{depthStr}{(isQuiescence ? "[Qui] " : "")}{move.ToEPDString(position),-6} | {evaluation}{(prune ? " | pruning" : "")}");
#pragma warning restore CS0618 // Type or member is obsolete

            //Console.ResetColor();
        }
    }

    [Conditional("DEBUG")]
    private static void PrintMessage(int plies, string message)
    {
        if (_logger.IsTraceEnabled)
        {
            var sb = new StringBuilder();
            for (int i = 0; i <= plies; ++i)
            {
                sb.Append("\t\t");
            }
            string depthStr = sb.ToString();

            _logger.Trace(depthStr + message);
        }
    }

    [Conditional("DEBUG")]
    private static void PrintMessage(string message)
    {
        if (_logger.IsTraceEnabled)
        {
            _logger.Trace(message);
        }
    }

    /// <summary>
    /// Assumes Configuration.EngineSettings.MaxDepth = 64
    /// </summary>
    [Conditional("DEBUG")]
    private unsafe void PrintPvTable(int target = -1, int source = -1, int movesToCopy = 0, int depth = 0)
    {
        if (depth != default)
        {
            Console.WriteLine($"PV Table at depth {depth}");
        }
        if (movesToCopy != default)
        {
            Console.WriteLine($"Copying {movesToCopy} moves");
        }

#pragma warning disable CS0618 // Type or member is obsolete
        Console.WriteLine(
(target != -1 ? $"src: {source}, tgt: {target}" + Environment.NewLine : "") +
$" {0,-3} {_pVTable.Pointer[0].ToEPDString(),-6} {_pVTable.Pointer[1].ToEPDString(),-6} {_pVTable.Pointer[2].ToEPDString(),-6} {_pVTable.Pointer[3].ToEPDString(),-6} {_pVTable.Pointer[4].ToEPDString(),-6} {_pVTable.Pointer[5].ToEPDString(),-6} {_pVTable.Pointer[6].ToEPDString(),-6} {_pVTable.Pointer[7].ToEPDString(),-6} {_pVTable.Pointer[8].ToEPDString(),-6} {_pVTable.Pointer[9].ToEPDString(),-6} {_pVTable.Pointer[10].ToEPDString(),-6}" + Environment.NewLine +
$" {64,-3}        {_pVTable.Pointer[64].ToEPDString(),-6} {_pVTable.Pointer[65].ToEPDString(),-6} {_pVTable.Pointer[66].ToEPDString(),-6} {_pVTable.Pointer[67].ToEPDString(),-6} {_pVTable.Pointer[68].ToEPDString(),-6} {_pVTable.Pointer[69].ToEPDString(),-6} {_pVTable.Pointer[70].ToEPDString(),-6} {_pVTable.Pointer[71].ToEPDString(),-6} {_pVTable.Pointer[72].ToEPDString(),-6} {_pVTable.Pointer[73].ToEPDString(),-6}" + Environment.NewLine +
$" {127,-3}               {_pVTable.Pointer[127].ToEPDString(),-6} {_pVTable.Pointer[128].ToEPDString(),-6} {_pVTable.Pointer[129].ToEPDString(),-6} {_pVTable.Pointer[130].ToEPDString(),-6} {_pVTable.Pointer[131].ToEPDString(),-6} {_pVTable.Pointer[132].ToEPDString(),-6} {_pVTable.Pointer[133].ToEPDString(),-6} {_pVTable.Pointer[134].ToEPDString(),-6} {_pVTable.Pointer[135].ToEPDString(),-6}" + Environment.NewLine +
$" {189,-3}                      {_pVTable.Pointer[189].ToEPDString(),-6} {_pVTable.Pointer[190].ToEPDString(),-6} {_pVTable.Pointer[191].ToEPDString(),-6} {_pVTable.Pointer[192].ToEPDString(),-6} {_pVTable.Pointer[193].ToEPDString(),-6} {_pVTable.Pointer[194].ToEPDString(),-6} {_pVTable.Pointer[195].ToEPDString(),-6} {_pVTable.Pointer[196].ToEPDString(),-6}" + Environment.NewLine +
$" {250,-3}                             {_pVTable.Pointer[250].ToEPDString(),-6} {_pVTable.Pointer[251].ToEPDString(),-6} {_pVTable.Pointer[252].ToEPDString(),-6} {_pVTable.Pointer[253].ToEPDString(),-6} {_pVTable.Pointer[254].ToEPDString(),-6} {_pVTable.Pointer[255].ToEPDString(),-6} {_pVTable.Pointer[256].ToEPDString(),-6}" + Environment.NewLine +
$" {310,-3}                                    {_pVTable.Pointer[310].ToEPDString(),-6} {_pVTable.Pointer[311].ToEPDString(),-6} {_pVTable.Pointer[312].ToEPDString(),-6} {_pVTable.Pointer[313].ToEPDString(),-6} {_pVTable.Pointer[314].ToEPDString(),-6} {_pVTable.Pointer[315].ToEPDString(),-6}" + Environment.NewLine +
$" {369,-3}                                           {_pVTable.Pointer[369].ToEPDString(),-6} {_pVTable.Pointer[370].ToEPDString(),-6} {_pVTable.Pointer[371].ToEPDString(),-6} {_pVTable.Pointer[372].ToEPDString(),-6} {_pVTable.Pointer[373].ToEPDString(),-6}" + Environment.NewLine +
$" {427,-3}                                                  {_pVTable.Pointer[427].ToEPDString(),-6} {_pVTable.Pointer[428].ToEPDString(),-6} {_pVTable.Pointer[429].ToEPDString(),-6} {_pVTable.Pointer[430].ToEPDString(),-6}" + Environment.NewLine +
$" {484,-3}                                                         {_pVTable.Pointer[484].ToEPDString(),-6} {_pVTable.Pointer[485].ToEPDString(),-6} {_pVTable.Pointer[486].ToEPDString(),-6}" + Environment.NewLine +
(target == -1 ? "------------------------------------------------------------------------------------" + Environment.NewLine : ""));
#pragma warning restore CS0618 // Type or member is obsolete
    }

#pragma warning restore S125 // Sections of code should not be commented out
#pragma warning restore S1199 // Nested code blocks should not be used

    #endregion
}
