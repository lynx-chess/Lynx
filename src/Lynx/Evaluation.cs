using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using static Lynx.EvaluationConstants;
using static Lynx.EvaluationParams;
using static Lynx.EvaluationPSQTs;

namespace Lynx.Model;

public unsafe partial class Position
{
    /// <summary>
    /// Evaluates material and position in a NegaMax style.
    /// That is, positive scores always favour playing <see cref="_side"/>.
    /// </summary>
    public (int Score, int Phase) StaticEvaluation() => StaticEvaluation(0);

    /// <summary>
    /// Evaluates material and position in a NegaMax style.
    /// That is, positive scores always favour playing <see cref="_side"/>.
    /// </summary>
    public (int Score, int Phase) StaticEvaluation(int movesWithoutCaptureOrPawnMove)
    {
        var kingPawnTable = new PawnTableElement[Constants.KingPawnHashSize];

        Span<Bitboard> buffer = stackalloc Bitboard[EvaluationContext.RequiredBufferSize];
        var evaluationContext = new EvaluationContext(buffer);

        return StaticEvaluation(movesWithoutCaptureOrPawnMove, kingPawnTable, ref evaluationContext);
    }

    /// <summary>
    /// Evaluates material and position in a NegaMax style.
    /// That is, positive scores always favour playing <see cref="_side"/>.
    /// </summary>
#if LYNX_MONO
    [MethodImpl(MethodImplOptions.NoInlining)]
#else
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
    public (int Score, int Phase) StaticEvaluation(int movesWithoutCaptureOrPawnMove, PawnTableElement[] pawnEvalTable, ref EvaluationContext evaluationContext)
    {
        //var result = OnlineTablebaseProber.EvaluationSearch(this, movesWithoutCaptureOrPawnMove, cancellationToken);
        //Debug.Assert(result < CheckMateBaseEvaluation, $"position {FEN()} returned tb eval out of bounds: {result}");
        //Debug.Assert(result > -CheckMateBaseEvaluation, $"position {FEN()} returned tb eval out of bounds: {result}");

        //if (result != OnlineTablebaseProber.NoResult)
        //{
        //    return result;
        //}

        int packedScore = 0;
        int gamePhase = 0;

        var whitePawns = PieceBitboards[(int)Piece.P];
        var blackPawns = PieceBitboards[(int)Piece.p];

        Bitboard whitePawnAttacks = whitePawns.ShiftUpRightAndLeft();
        Bitboard blackPawnAttacks = blackPawns.ShiftDownRightAndLeft();

        evaluationContext.AttacksBySide[(int)Side.White] = evaluationContext.Attacks[(int)Piece.P] = whitePawnAttacks;
        evaluationContext.AttacksBySide[(int)Side.Black] = evaluationContext.Attacks[(int)Piece.p] = blackPawnAttacks;

        evaluationContext.DoubleAttacksBySide[(int)Side.White] = whitePawns.ShiftUpRight() & whitePawns.ShiftUpLeft();
        evaluationContext.DoubleAttacksBySide[(int)Side.Black] = blackPawns.ShiftDownRight() & blackPawns.ShiftDownLeft();

        var whiteKing = PieceBitboards[(int)Piece.K].GetLS1BIndex();
        var blackKing = PieceBitboards[(int)Piece.k].GetLS1BIndex();

        var whiteBucket = PSQTBucketLayout[whiteKing];
        var blackBucket = PSQTBucketLayout[blackKing ^ 56];

        Debug.Assert((uint)blackKing < KingRing.Length);
        int whitePawnKingRingAttacks = (whitePawnAttacks & EvaluationTablesPinned.KingRing[blackKing]).CountBits();
        evaluationContext.IncreaseEnemyKingDanger((int)Side.White, KingDangerPawnRingAttack * whitePawnKingRingAttacks);

        Debug.Assert((uint)whiteKing < KingRing.Length);
        int blackPawnKingRingAttacks = (blackPawnAttacks & EvaluationTablesPinned.KingRing[whiteKing]).CountBits();
        evaluationContext.IncreaseEnemyKingDanger((int)Side.Black, KingDangerPawnRingAttack * blackPawnKingRingAttacks);

        if (!IsIncrementalEval)
        {
            RecalculateIncrementalEval(whiteBucket, blackBucket);
        }

        packedScore = IncrementalEvalAccumulator;
        gamePhase = IncrementalPhaseAccumulator;

        var kingPawnIndex = _kingPawnUniqueIdentifier & Constants.KingPawnHashMask;
        ref var entry = ref pawnEvalTable[kingPawnIndex];

        // pawnEvalTable hit: We can reuse cached eval for pawn additional evaluation + PieceProtectedByPawnBonus + KingShieldBonus
        if (entry.Key == _kingPawnUniqueIdentifier)
        {
            packedScore += entry.PackedScore;
        }
        // Not hit in pawnEvalTable table
        else
        {
            var pawnScore = PawnStructureEvaluation(whitePawns, blackPawns, whitePawnAttacks, blackPawnAttacks, whiteKing, blackKing, whitePawnKingRingAttacks, blackPawnKingRingAttacks);

            var whitePawnsCopy = whitePawns;
            while (whitePawnsCopy.NotEmpty())
            {
                whitePawnsCopy = whitePawnsCopy.WithoutLS1B(out var pieceSquareIndex);

                pawnScore += PawnAdditionalEvaluation(ref evaluationContext, whiteBucket, blackBucket, pieceSquareIndex, (int)Piece.P, whiteKing, blackKing);
            }

            var blackPawnsCopy = blackPawns;
            while (blackPawnsCopy.NotEmpty())
            {
                blackPawnsCopy = blackPawnsCopy.WithoutLS1B(out var pieceSquareIndex);

                pawnScore -= PawnAdditionalEvaluation(ref evaluationContext, blackBucket, whiteBucket, pieceSquareIndex, (int)Piece.p, blackKing, whiteKing);
            }

            entry.Update(_kingPawnUniqueIdentifier, pawnScore);
            packedScore += pawnScore;
        }

        packedScore += PiecesAdditionalEvaluation(ref evaluationContext, (int)Side.White, whiteBucket, blackBucket, whitePawnAttacks, blackPawnAttacks, blackKing)
            - PiecesAdditionalEvaluation(ref evaluationContext, (int)Side.Black, blackBucket, whiteBucket, blackPawnAttacks, whitePawnAttacks, whiteKing);

        // Kings - they can't be incremental due to the king buckets
        packedScore +=
            PSQT(whiteBucket, blackBucket, (int)Piece.K, whiteKing)
            + PSQT(blackBucket, whiteBucket, (int)Piece.k, blackKing);

        packedScore +=
            KingAdditionalEvaluation(whiteKing, whiteBucket, (int)Side.White, blackPawnAttacks)
            - KingAdditionalEvaluation(blackKing, blackBucket, (int)Side.Black, whitePawnAttacks);

        Debug.Assert((uint)whiteKing < BoardLength);
        var whiteKingAttacks = Attacks.KingAttacks[whiteKing];
        evaluationContext.AddAttacks((int)Piece.K, (int)Side.White, whiteKingAttacks);

        Debug.Assert((uint)blackKing < BoardLength);
        var blackKingAttacks = Attacks.KingAttacks[blackKing];
        evaluationContext.AddAttacks((int)Piece.k, (int)Side.Black, blackKingAttacks);

        // King mobility
        var whiteKingAttacksCount =
            (whiteKingAttacks
                & (~(whitePawns | blackPawnAttacks)))
            .CountBits();

        var blackKingAttacksCount =
            (blackKingAttacks
                & (~(blackPawns | whitePawnAttacks)))
            .CountBits();

        Debug.Assert((uint)whiteKingAttacksCount < KingMobilityBonus.Length);
        Debug.Assert((uint)blackKingAttacksCount < KingMobilityBonus.Length);
        packedScore += EvaluationTablesPinned.KingMobilityBonus[whiteKingAttacksCount]
            - EvaluationTablesPinned.KingMobilityBonus[blackKingAttacksCount];

        AssertAttackPopulation(ref evaluationContext);

        // Bishop pair bonus
        if (PieceBitboards[(int)Piece.B].CountBits() >= 2)
        {
            packedScore += BishopPairBonus;
        }

        if (PieceBitboards[(int)Piece.b].CountBits() >= 2)
        {
            packedScore -= BishopPairBonus;
        }

        // Pieces attacked by pawns bonus
        packedScore += PieceAttackedByPawnPenalty
            * ((blackPawnAttacks & OccupancyBitboards[(int)Side.White] /* & (~whitePawns) */).CountBits()
                - (whitePawnAttacks & OccupancyBitboards[(int)Side.Black] /* & (~blackPawns) */).CountBits());

        // Restricted squares
        packedScore += RestrictedSquares(ref evaluationContext, (int)Side.White, (int)Side.Black)
            - RestrictedSquares(ref evaluationContext, (int)Side.Black, (int)Side.White);

        // Threats
        packedScore += Threats(ref evaluationContext, side: Side.White, oppositeSide: (int)Side.Black)
            - Threats(ref evaluationContext, side: Side.Black, oppositeSide: (int)Side.White);

        // Checks
        packedScore += Checks(ref evaluationContext, (int)Side.White, (int)Side.Black)
            - Checks(ref evaluationContext, (int)Side.Black, (int)Side.White);

        // King danger
        packedScore += KingDanger(ref evaluationContext, blackKing, (int)Side.Black, (int)Side.White)
            - KingDanger(ref evaluationContext, whiteKing, (int)Side.White, (int)Side.Black);

        if (gamePhase > MaxPhase)    // Early promotions
        {
            gamePhase = MaxPhase;
        }

        int endGamePhase = MaxPhase - gamePhase;

        var middleGameScore = Utils.UnpackMG(packedScore);
        var endGameScore = Utils.UnpackEG(packedScore);
        var eval = ((middleGameScore * gamePhase) + (endGameScore * endGamePhase)) / MaxPhase;

        int totalPawnsCount = whitePawns.CountBits() + blackPawns.CountBits();

        // Few pieces endgames
        if (gamePhase <= 5)
        {
            // Pawnless endgames
            if (totalPawnsCount == 0)
            {
                switch (gamePhase)
                {
                    case 5:
                        {
                            // RB vs R, RN vs R - scale it down due to the chances of it being a draw
                            if (PieceBitboards[(int)Piece.R].CountBits() == 1 && PieceBitboards[(int)Piece.r].CountBits() == 1)
                            {
                                eval >>= 1; // /2
                            }

                            break;
                        }
                    case 4:
                        {
                            // Rook vs 2 minors and R vs r should be a draw
                            if ((PieceBitboards[(int)Piece.R].NotEmpty() && (PieceBitboards[(int)Piece.B] | PieceBitboards[(int)Piece.N]).Empty())
                                || (PieceBitboards[(int)Piece.r].NotEmpty() && (PieceBitboards[(int)Piece.b] | PieceBitboards[(int)Piece.n]).Empty()))
                            {
                                eval >>= 1; // /2
                            }

                            break;
                        }
                    case 3:
                        {
                            var winningSideOffset = Utils.PieceOffset(eval >= 0);

                            if (PieceBitboards[(int)Piece.N + winningSideOffset].CountBits() == 2)      // NN vs N, NN vs B
                            {
                                return (EvaluationConstants.DrawScore, gamePhase);
                            }

                            // Rook vs a minor is a draw
                            // Without rooks, only BB vs N is a win and BN vs N can have some chances

                            eval >>= 1; // /2

                            break;
                        }
                    case 2:
                        {
                            var whiteKnightsCount = PieceBitboards[(int)Piece.N].CountBits();

                            if (whiteKnightsCount + PieceBitboards[(int)Piece.n].CountBits() == 2            // NN vs -, N vs N
                                    || whiteKnightsCount + PieceBitboards[(int)Piece.B].CountBits() == 1)    // B vs N, B vs B
                            {
                                return (EvaluationConstants.DrawScore, gamePhase);
                            }

                            break;
                        }
                    case 1:
                    case 0:
                        {
                            return (EvaluationConstants.DrawScore, gamePhase);
                        }
                }
            }
            else
            {
                var winningSideOffset = Utils.PieceOffset(eval >= 0);

                if (gamePhase == 1)
                {
                    if (PieceBitboards[(int)Piece.B + winningSideOffset].NotEmpty()
                        && (PieceBitboards[(int)Piece.P + winningSideOffset] & Constants.NotAorH).Empty())
                    {
                        if (IsBishopPawnDraw(winningSideOffset))
                        {
                            return (EvaluationConstants.DrawScore, gamePhase);
                        }

                        // We can reduce the rest of positions, i.e. if the king hasn't reached the corner
                        // This also reduces won positions, but it shouldn't matter
                        eval >>= 1; // /2
                    }
                }
                else if (gamePhase == 2)
                {
                    if (totalPawnsCount == 1)
                    {
                        eval >>= 1; // /2
                    }

                    var whiteBishops = PieceBitboards[(int)Piece.B];
                    var blackBishops = PieceBitboards[(int)Piece.b];

                    // Opposite color bishop endgame with pawns are even more drawish
                    if (whiteBishops > 0
                        && blackBishops > 0
                        && BoardSquareExtensions.DifferentColor(
                            whiteBishops.GetLS1BIndex(),
                            blackBishops.GetLS1BIndex()))
                    {
                        eval >>= 1; // /2
                    }
                }
            }
        }

        // Endgame scaling with pawn count, formula yoinked from Sirius
        eval = (int)(eval * ((80 + (totalPawnsCount * 7)) / 128.0));

        // 50 moves rule distance scaling
        eval = ScaleEvalWith50MovesDrawDistance(eval, movesWithoutCaptureOrPawnMove);

        eval = Math.Clamp(eval, MinStaticEval, MaxStaticEval);

        var sideEval = _side == Side.White
            ? eval
            : -eval;

        return (sideEval, gamePhase);
    }

    /// <summary>
    /// PSQT and phase of all the pieces except the kings, needed when a king moves to a different bucket.
    /// Updated incrementally by <see cref="MakeMove(int)"/> the rest of the time
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RecalculateIncrementalEval(int whiteBucket, int blackBucket)
    {
        int packedScore = 0;
        int phase = 0;

        for (int pieceIndex = (int)Piece.P; pieceIndex < (int)Piece.K; ++pieceIndex)
        {
            var bitboard = PieceBitboards[pieceIndex];
            phase += GamePhaseByPiece[pieceIndex] * bitboard.CountBits();

            while (bitboard.NotEmpty())
            {
                bitboard = bitboard.WithoutLS1B(out var pieceSquareIndex);
                packedScore += PSQT(whiteBucket, blackBucket, pieceIndex, pieceSquareIndex);
            }
        }

        for (int pieceIndex = (int)Piece.p; pieceIndex < (int)Piece.k; ++pieceIndex)
        {
            var bitboard = PieceBitboards[pieceIndex];
            phase += GamePhaseByPiece[pieceIndex] * bitboard.CountBits();

            while (bitboard.NotEmpty())
            {
                bitboard = bitboard.WithoutLS1B(out var pieceSquareIndex);
                packedScore += PSQT(blackBucket, whiteBucket, pieceIndex, pieceSquareIndex);
            }
        }

        IncrementalEvalAccumulator = packedScore;
        IncrementalPhaseAccumulator = phase;
        IsIncrementalEval = true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Phase()
    {
        var gamePhase = IsIncrementalEval
            ? IncrementalPhaseAccumulator
            : PhaseFromScratch();

        return (gamePhase > MaxPhase)    // Early promotions
            ? MaxPhase
            : gamePhase;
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

    /// <summary>
    /// Knights, bishops, rooks and queens
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int PiecesAdditionalEvaluation(ref EvaluationContext evaluationContext, int side, int bucket, int oppositeSideBucket, Bitboard sameSidePawnAttacks, Bitboard enemyPawnAttacks, int oppositeSideKingSquare)
    {
        var offset = Utils.PieceOffset(side);
        int packedBonus = 0;

        var knights = PieceBitboards[(int)Piece.N + offset];
        packedBonus += EvaluationTablesPinned.PieceProtectedByPawnBonus[(int)Piece.N] * (sameSidePawnAttacks & knights).CountBits();
        while (knights.NotEmpty())
        {
            knights = knights.WithoutLS1B(out var square);
            packedBonus += KnightAdditionalEvaluation(ref evaluationContext, square, (int)Piece.N + offset, side, enemyPawnAttacks, oppositeSideKingSquare);
        }

        var bishops = PieceBitboards[(int)Piece.B + offset];
        packedBonus += EvaluationTablesPinned.PieceProtectedByPawnBonus[(int)Piece.B] * (sameSidePawnAttacks & bishops).CountBits();
        while (bishops.NotEmpty())
        {
            bishops = bishops.WithoutLS1B(out var square);
            packedBonus += BishopAdditionalEvaluation(ref evaluationContext, square, (int)Piece.B + offset, side, enemyPawnAttacks, oppositeSideKingSquare);
        }

        var rooks = PieceBitboards[(int)Piece.R + offset];
        packedBonus += EvaluationTablesPinned.PieceProtectedByPawnBonus[(int)Piece.R] * (sameSidePawnAttacks & rooks).CountBits();
        while (rooks.NotEmpty())
        {
            rooks = rooks.WithoutLS1B(out var square);
            packedBonus += RookAdditionalEvaluation(ref evaluationContext, square, bucket, oppositeSideBucket, (int)Piece.R + offset, side, enemyPawnAttacks, oppositeSideKingSquare);
        }

        var queens = PieceBitboards[(int)Piece.Q + offset];
        packedBonus += EvaluationTablesPinned.PieceProtectedByPawnBonus[(int)Piece.Q] * (sameSidePawnAttacks & queens).CountBits();
        while (queens.NotEmpty())
        {
            queens = queens.WithoutLS1B(out var square);
            packedBonus += QueenAdditionalEvaluation(ref evaluationContext, square, (int)Piece.Q + offset, side, enemyPawnAttacks, oppositeSideKingSquare);
        }

        return packedBonus;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int PawnAdditionalEvaluation(ref EvaluationContext evaluationContext, int bucket, int oppositeSideBucket, int squareIndex, int pieceIndex, int sameSideKingSquare, int oppositeSideKingSquare)
    {
        int packedBonus = 0;

        var rank = Constants.Rank(squareIndex);
        var oppositeSide = (int)Side.Black;
        ulong passedPawnsMask;
        int pushSquare;

        if (pieceIndex == (int)Piece.p)
        {
            rank = 7 - rank;
            oppositeSide = (int)Side.White;
            Debug.Assert((uint)squareIndex < Masks.BlackPassedPawnMasks.Length);
            passedPawnsMask = EvaluationTablesPinned.BlackPassedPawnMasks[squareIndex];
            pushSquare = squareIndex + 8;
        }
        else
        {
            Debug.Assert((uint)squareIndex < Masks.WhitePassedPawnMasks.Length);
            passedPawnsMask = EvaluationTablesPinned.WhitePassedPawnMasks[squareIndex];
            pushSquare = squareIndex - 8;
        }

        var oppositeSidePawns = PieceBitboards[(int)Piece.p - pieceIndex];

        // Isolated pawn
        Debug.Assert((uint)squareIndex < Masks.IsolatedPawnMasks.Length);
        if ((PieceBitboards[pieceIndex] & EvaluationTablesPinned.IsolatedPawnMasks[squareIndex]).Empty())
        {
            Debug.Assert((uint)Constants.File(squareIndex) < IsolatedPawnPenalty.Length);
            packedBonus += EvaluationTablesPinned.IsolatedPawnPenalty[Constants.File(squareIndex)];
        }
        // Backwards pawn
        else if (!evaluationContext.Attacks[pieceIndex].GetBit(squareIndex)
            && (oppositeSidePawns.GetBit(pushSquare)                                            // Blocked
                || evaluationContext.Attacks[(int)Piece.p - pieceIndex].GetBit(pushSquare)))    // Push square attacked by opponent pawns
        {
            Debug.Assert((uint)rank < BackwardsPawnPenalty.Length);
            packedBonus += EvaluationTablesPinned.BackwardsPawnPenalty[rank];
        }

        // Passed pawn
        if ((oppositeSidePawns & passedPawnsMask).Empty())
        {
            // Passed pawn without opponent pieces ahead (in its passed pawn mask)
            if ((passedPawnsMask & OccupancyBitboards[oppositeSide]).Empty())
            {
                Debug.Assert((uint)bucket < PassedPawnNoEnemiesAheadBonus.Length && (uint)rank < PassedPawnNoEnemiesAheadBonus[bucket].Length);
                Debug.Assert((uint)oppositeSideBucket < PassedPawnNoEnemiesAheadEnemyBonus.Length && (uint)rank < PassedPawnNoEnemiesAheadEnemyBonus[oppositeSideBucket].Length);
                packedBonus += EvaluationTablesPinned.PassedPawnNoEnemiesAheadBonus[(bucket * 8) + rank];
                packedBonus += EvaluationTablesPinned.PassedPawnNoEnemiesAheadEnemyBonus[(oppositeSideBucket * 8) + rank];
            }

            // King distance to passed pawn
            Debug.Assert((uint)squareIndex < Constants.ChebyshevDistance.Length && (uint)sameSideKingSquare < Constants.ChebyshevDistance[squareIndex].Length);
            var friendlyKingDistance = EvaluationTablesPinned.ChebyshevDistance[(squareIndex * 64) + sameSideKingSquare];

            // Enemy king distance to passed pawn
            Debug.Assert((uint)squareIndex < Constants.ChebyshevDistance.Length && (uint)oppositeSideKingSquare < Constants.ChebyshevDistance[squareIndex].Length);
            var enemyKingDistance = EvaluationTablesPinned.ChebyshevDistance[(squareIndex * 64) + oppositeSideKingSquare];

            Debug.Assert((uint)bucket < PassedPawnBonus.Length && (uint)rank < PassedPawnBonus[bucket].Length);
            Debug.Assert((uint)oppositeSideBucket < PassedPawnEnemyBonus.Length && (uint)rank < PassedPawnEnemyBonus[oppositeSideBucket].Length);
            Debug.Assert((uint)friendlyKingDistance < FriendlyKingDistanceToPassedPawnBonus.Length);
            Debug.Assert((uint)enemyKingDistance < EnemyKingDistanceToPassedPawnPenalty.Length);
            packedBonus += EvaluationTablesPinned.PassedPawnBonus[(bucket * 8) + rank]
                + EvaluationTablesPinned.PassedPawnEnemyBonus[(oppositeSideBucket * 8) + rank]
                + EvaluationTablesPinned.FriendlyKingDistanceToPassedPawnBonus[friendlyKingDistance]
                + EvaluationTablesPinned.EnemyKingDistanceToPassedPawnPenalty[enemyKingDistance];
        }

        // Pawn phalanx
        if (Constants.File(squareIndex) != 7 && PieceBitboards[pieceIndex].GetBit(squareIndex + 1))
        {
            Debug.Assert((uint)rank < PawnPhalanxBonus.Length);
            packedBonus += EvaluationTablesPinned.PawnPhalanxBonus[rank];
        }

        return packedBonus;
    }

    /// <summary>
    /// Pawn structure evaluations terms that we save in pawnEvalTable, besides <see cref="PawnAdditionalEvaluation"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int PawnStructureEvaluation(
        ulong whitePawns, ulong blackPawns,
        ulong whitePawnAttacks, ulong blackPawnAttacks,
        int whiteKing, int blackKing,
        int whitePawnKingRingAttacks, int blackPawnKingRingAttacks)
    {
        int pawnScore = 0;

        // King pawn shield bonus
        pawnScore += KingPawnShield(whiteKing, whitePawns, blackPawnAttacks);
        pawnScore -= KingPawnShield(blackKing, blackPawns, whitePawnAttacks);

        // Pieces protected by pawns bonus
        Debug.Assert((uint)Piece.P < PieceProtectedByPawnBonus.Length);
        pawnScore += EvaluationTablesPinned.PieceProtectedByPawnBonus[(int)Piece.P] * (whitePawnAttacks & whitePawns).CountBits();
        pawnScore -= EvaluationTablesPinned.PieceProtectedByPawnBonus[(int)Piece.P] * (blackPawnAttacks & blackPawns).CountBits();

        // King ring attacks
        pawnScore += PawnKingRingAttacksBonus * whitePawnKingRingAttacks;
        pawnScore -= PawnKingRingAttacksBonus * blackPawnKingRingAttacks;

        // Pawn islands
        pawnScore += PawnIslands(whitePawns, blackPawns);

        // Doubled pawns
        pawnScore += DoubledPawns(whitePawns);
        pawnScore -= DoubledPawns(blackPawns);

        return pawnScore;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int KnightAdditionalEvaluation(ref EvaluationContext evaluationContext, int squareIndex, int pieceIndex, int pieceSide, Bitboard enemyPawnAttacks, int oppositeSideKingSquare)
    {
        const int pawnToKnightOffset = (int)Piece.N - (int)Piece.P;
        var sameSidePawns = PieceBitboards[pieceIndex - pawnToKnightOffset];

        Debug.Assert((uint)squareIndex < BoardLength);
        var attacks = Attacks.KnightAttacks[squareIndex];
        evaluationContext.AddAttacks(pieceIndex, pieceSide, attacks);

        // Mobility
        var squaresToExcludeFromMobility = ~(sameSidePawns | enemyPawnAttacks);
        var mobility = (attacks & squaresToExcludeFromMobility).CountBits();
        Debug.Assert((uint)mobility < KnightMobilityBonus.Length);
        var packedBonus = EvaluationTablesPinned.KnightMobilityBonus[mobility];

        // King ring attacks
        Debug.Assert((uint)oppositeSideKingSquare < KingRing.Length);
        var kingRing = EvaluationTablesPinned.KingRing[oppositeSideKingSquare];
        var kingRingAttacksCount = (attacks & kingRing).CountBits();
        packedBonus += KnightKingRingAttacksBonus * kingRingAttacksCount;

        evaluationContext.IncreaseEnemyKingDanger(pieceSide, KingDangerKnightRingAttack * kingRingAttacksCount);

        // Knight outposts
        var isWhite = pieceSide == (int)Side.White;

        var outpostRanks = isWhite
            ? Constants.WhiteOutpostRanks
            : Constants.BlackOutpostRanks;

        var currentAndPotentialEnemyPawnAttacks = isWhite
            ? enemyPawnAttacks.FillDown()
            : enemyPawnAttacks.FillUp();

        var outposts = outpostRanks & sameSidePawns.PawnAttacks((Side)pieceSide) & ~currentAndPotentialEnemyPawnAttacks;

        if (outposts.GetBit(squareIndex))
        {
            packedBonus += KnightOutpostBonus;
        }
        else if ((attacks & outposts & ~OccupancyBitboards[pieceSide]).NotEmpty())
        {
            packedBonus += KnightReachableOutpostBonus;
        }

        return packedBonus;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int BishopAdditionalEvaluation(ref EvaluationContext evaluationContext, int squareIndex, int pieceIndex, int pieceSide, Bitboard enemyPawnAttacks, int oppositeSideKingSquare)
    {
        const int pawnToBishopOffset = (int)Piece.B - (int)Piece.P;
        var sameSidePawns = PieceBitboards[pieceIndex - pawnToBishopOffset];

        var occupancy = OccupancyBitboards[(int)Side.Both];
        var attacks = Attacks.BishopAttacks(squareIndex, occupancy);
        evaluationContext.AddAttacks(pieceIndex, pieceSide, attacks);

        // Mobility
        var squaresToExcludeFromMobility = ~(sameSidePawns | enemyPawnAttacks);
        var mobility = (attacks & squaresToExcludeFromMobility).CountBits();
        Debug.Assert((uint)mobility < BishopMobilityBonus.Length);
        var packedBonus = EvaluationTablesPinned.BishopMobilityBonus[mobility];

        // King ring attacks
        Debug.Assert((uint)oppositeSideKingSquare < KingRing.Length);
        var kingRing = EvaluationTablesPinned.KingRing[oppositeSideKingSquare];
        var kingRingAttacksCount = (attacks & kingRing).CountBits();
        packedBonus += BishopKingRingAttacksBonus * kingRingAttacksCount;

        evaluationContext.IncreaseEnemyKingDanger(pieceSide, KingDangerBishopRingAttack * kingRingAttacksCount);

        // Bad bishop
        var sameColorPawns = sameSidePawns &
            (BoardSquareExtensions.IsDarkSquare(squareIndex)
                ? Constants.DarkSquaresBitboard
                : Constants.LightSquaresBitboard);

        // Allowing playing positions with > 8 pawns
        var sameColorPawnsCount = sameColorPawns.CountBits() % 9;

        Debug.Assert((uint)sameColorPawnsCount < BadBishop_SameColorPawnsPenalty.Length);
        packedBonus += EvaluationTablesPinned.BadBishop_SameColorPawnsPenalty[sameColorPawnsCount];

        // Blocked central pawns
        var sameSideCentralPawns = sameSidePawns & Constants.CentralFiles;

        var pawnBlockerSquares = pieceSide == (int)Side.White
            ? sameSideCentralPawns.ShiftUp()
            : sameSideCentralPawns.ShiftDown();

        var pawnBlockers = pawnBlockerSquares & OccupancyBitboards[Utils.OppositeSide(pieceSide)];

        Debug.Assert((uint)pawnBlockers.CountBits() < BadBishop_BlockedCentralPawnsPenalty.Length);
        packedBonus += EvaluationTablesPinned.BadBishop_BlockedCentralPawnsPenalty[pawnBlockers.CountBits()];

        // Bishop in unblocked long diagonals
        if ((attacks & Constants.CentralSquares).CountBits() == 2)
        {
            packedBonus += BishopInUnblockedLongDiagonalBonus;
        }

        if (!Configuration.EngineSettings.IsChess960        // Can't happen in standard chess
            || !Constants.Corners.GetBit(squareIndex))      // Saves some checks if no bishop in a corner at all
        {
            return packedBonus;
        }

        // Cornered/trapped bishop
        if (pieceIndex == (int)Piece.B)
        {
            if (squareIndex == (int)BoardSquare.a1 && Board[(int)BoardSquare.b2] == (int)Piece.P)
            {
                if (Board[(int)BoardSquare.b3] == (int)Piece.None)
                {
                    packedBonus += BishopCorneredPenalty;
                }
                else
                {
                    packedBonus += BishopCorneredAndBlockedPenalty;
                }
            }
            else if (squareIndex == (int)BoardSquare.h1 && Board[(int)BoardSquare.g2] == (int)Piece.P)
            {
                if (Board[(int)BoardSquare.g3] == (int)Piece.None)
                {
                    packedBonus += BishopCorneredPenalty;
                }
                else
                {
                    packedBonus += BishopCorneredAndBlockedPenalty;
                }
            }
        }
        else
        {
            if (squareIndex == (int)BoardSquare.a8 && Board[(int)BoardSquare.b7] == (int)Piece.p)
            {
                if (Board[(int)BoardSquare.b6] == (int)Piece.None)
                {
                    packedBonus += BishopCorneredPenalty;
                }
                else
                {
                    packedBonus += BishopCorneredAndBlockedPenalty;
                }
            }
            else if (squareIndex == (int)BoardSquare.h8 && Board[(int)BoardSquare.g7] == (int)Piece.p)
            {
                if (Board[(int)BoardSquare.g6] == (int)Piece.None)
                {
                    packedBonus += BishopCorneredPenalty;
                }
                else
                {
                    packedBonus += BishopCorneredAndBlockedPenalty;
                }
            }
        }

        return packedBonus;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int RookAdditionalEvaluation(ref EvaluationContext evaluationContext, int squareIndex, int bucket, int oppositeSideBucket, int pieceIndex, int pieceSide, Bitboard enemyPawnAttacks, int oppositeSideKingSquare)
    {
        const int pawnToRookOffset = (int)Piece.R - (int)Piece.P;
        var sameSidePawns = PieceBitboards[pieceIndex - pawnToRookOffset];

        var occupancy = OccupancyBitboards[(int)Side.Both];
        var attacks = Attacks.RookAttacks(squareIndex, occupancy);
        evaluationContext.AddAttacks(pieceIndex, pieceSide, attacks);

        // Mobility
        var squaresToExcludeFromMobility = ~(sameSidePawns | enemyPawnAttacks);
        var mobility = (attacks & squaresToExcludeFromMobility).CountBits();
        Debug.Assert((uint)mobility < RookMobilityBonus.Length);
        var packedBonus = EvaluationTablesPinned.RookMobilityBonus[mobility];

        // King ring attacks
        Debug.Assert((uint)oppositeSideKingSquare < KingRing.Length);
        var kingRing = EvaluationTablesPinned.KingRing[oppositeSideKingSquare];
        var kingRingAttacksCount = (attacks & kingRing).CountBits();
        packedBonus += RookKingRingAttacksBonus * kingRingAttacksCount;

        evaluationContext.IncreaseEnemyKingDanger(pieceSide, KingDangerRookRingAttack * kingRingAttacksCount);

        var fileMask = Masks.FileMask(squareIndex);

        // Rook on open file
        if (((PieceBitboards[(int)Piece.P] | PieceBitboards[(int)Piece.p]) & fileMask).Empty())
        {
            var file = Constants.File(squareIndex);
            Debug.Assert((uint)bucket < OpenFileRookBonus.Length && (uint)file < OpenFileRookBonus[bucket].Length);
            Debug.Assert((uint)oppositeSideBucket < OpenFileRookEnemyBonus.Length && (uint)file < OpenFileRookEnemyBonus[oppositeSideBucket].Length);
            packedBonus += EvaluationTablesPinned.OpenFileRookBonus[(bucket * 8) + file];
            packedBonus += EvaluationTablesPinned.OpenFileRookEnemyBonus[(oppositeSideBucket * 8) + file];
        }
        // Rook on semi-open file
        else if ((sameSidePawns & fileMask).Empty())
        {
            var file = Constants.File(squareIndex);
            Debug.Assert((uint)bucket < SemiOpenFileRookBonus.Length && (uint)file < SemiOpenFileRookBonus[bucket].Length);
            Debug.Assert((uint)oppositeSideBucket < SemiOpenFileRookEnemyBonus.Length && (uint)file < SemiOpenFileRookEnemyBonus[oppositeSideBucket].Length);
            packedBonus += EvaluationTablesPinned.SemiOpenFileRookBonus[(bucket * 8) + file];
            packedBonus += EvaluationTablesPinned.SemiOpenFileRookEnemyBonus[(oppositeSideBucket * 8) + file];
        }

        // Connected rooks
        if ((attacks & PieceBitboards[pieceIndex]).CountBits() >= 1)
        {
            var rank = Constants.Rank(squareIndex);

            if (pieceIndex == (int)Piece.r)
            {
                rank = 7 - rank;
            }

            Debug.Assert((uint)rank < ConnectedRooksBonus.Length);
            packedBonus += EvaluationTablesPinned.ConnectedRooksBonus[rank];
        }

        return packedBonus;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int QueenAdditionalEvaluation(ref EvaluationContext evaluationContext, int squareIndex, int pieceIndex, int pieceSide, Bitboard enemyPawnAttacks, int oppositeSideKingSquare)
    {
        const int pawnToQueenOffset = (int)Piece.Q - (int)Piece.P;
        var sameSidePawns = PieceBitboards[pieceIndex - pawnToQueenOffset];

        var occupancy = OccupancyBitboards[(int)Side.Both];
        var attacks = Attacks.QueenAttacks(squareIndex, occupancy);
        evaluationContext.AddAttacks(pieceIndex, pieceSide, attacks);

        // Mobility
        var squaresToExcludeFromMobility = ~(sameSidePawns | enemyPawnAttacks);
        var mobility = (attacks & squaresToExcludeFromMobility).CountBits();
        Debug.Assert((uint)mobility < QueenMobilityBonus.Length);
        var packedBonus = EvaluationTablesPinned.QueenMobilityBonus[mobility];

        // King ring attacks
        Debug.Assert((uint)oppositeSideKingSquare < KingRing.Length);
        var kingRing = EvaluationTablesPinned.KingRing[oppositeSideKingSquare];
        var kingRingAttacksCount = (attacks & kingRing).CountBits();
        packedBonus += QueenKingRingAttacksBonus * kingRingAttacksCount;

        evaluationContext.IncreaseEnemyKingDanger(pieceSide, KingDangerQueenRingAttack * kingRingAttacksCount);

        return packedBonus;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int KingAdditionalEvaluation(int squareIndex, int bucket, int pieceSide, Bitboard enemyPawnAttacks)
    {
        // Virtual mobility (as if Queen)
        var attacksCount =
            (Attacks.QueenAttacks(squareIndex, OccupancyBitboards[(int)Side.Both])
            & ~(OccupancyBitboards[pieceSide] | enemyPawnAttacks)).CountBits();
        Debug.Assert((uint)attacksCount < VirtualKingMobilityBonus.Length);
        int packedBonus = EvaluationTablesPinned.VirtualKingMobilityBonus[attacksCount];

        var kingSideOffset = Utils.PieceOffset(pieceSide);

        // Opposite side rooks or queens on the board
        if ((PieceBitboards[(int)Piece.r - kingSideOffset] + PieceBitboards[(int)Piece.q - kingSideOffset]).NotEmpty())
        {
            var file = Masks.FileMask(squareIndex);

            // King on open file
            if (((PieceBitboards[(int)Piece.P] | PieceBitboards[(int)Piece.p]) & file).Empty())
            {
                Debug.Assert((uint)bucket < OpenFileKingPenalty.Length && (uint)Constants.File(squareIndex) < OpenFileKingPenalty[bucket].Length);
                packedBonus += EvaluationTablesPinned.OpenFileKingPenalty[(bucket * 8) + (Constants.File(squareIndex))];
            }
            // King on semi-open file
            else if ((PieceBitboards[(int)Piece.P + kingSideOffset] & file).Empty())
            {
                Debug.Assert((uint)bucket < SemiOpenFileKingPenalty.Length && (uint)Constants.File(squareIndex) < SemiOpenFileKingPenalty[bucket].Length);
                packedBonus += EvaluationTablesPinned.SemiOpenFileKingPenalty[(bucket * 8) + (Constants.File(squareIndex))];
            }
        }

        // Pawn king shield included next to pawn additional eval

        return packedBonus;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int KingPawnShield(int squareIndex, Bitboard sameSidePawns, Bitboard oppositeSidePawnAttacks)
    {
        Debug.Assert((uint)squareIndex < BoardLength);
        var kingShield = Attacks.KingAttacks[squareIndex] & sameSidePawns;
        var kingShieldCount = kingShield.CountBits();

        var nonAttackedShieldCount = (kingShield & (~oppositeSidePawnAttacks)).CountBits();

        return (KingShieldBonus * (kingShieldCount - nonAttackedShieldCount))
            + (KingShieldNonAttackedBonus * nonAttackedShieldCount);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int KingDanger(ref EvaluationContext evaluationContext, int kingSquare, int side, int oppositeSide)
    {
        var danger = side == (int)Side.White
            ? evaluationContext.WhiteKingDanger
            : evaluationContext.BlackKingDanger;

        danger += KingDangerWeakRingSquare * WeakKingRingSquares(ref evaluationContext, kingSquare, side, oppositeSide);

        Debug.Assert((uint)((side * 8) + Constants.File(kingSquare)) < KingFlank.Length);

        var flank = EvaluationTablesPinned.KingFlank[(side * 8) + Constants.File(kingSquare)];

        danger += (KingDangerFlankAttack * (flank & evaluationContext.AttacksBySide[oppositeSide]).CountBits())
            + (KingDangerFlankDoubleAttack * (flank & evaluationContext.DoubleAttacksBySide[oppositeSide]).CountBits())
            + (KingDangerFlankDefense * (flank & evaluationContext.AttacksBySide[side]).CountBits())
            + (KingDangerFlankDoubleDefense * (flank & evaluationContext.DoubleAttacksBySide[side]).CountBits());

        if (PieceBitboards[(int)Piece.Q + Utils.PieceOffset(oppositeSide)].Empty())
        {
            danger += KingDangerNoQueen;
        }

        return Utils.Pack((short)AdjustKingDanger(danger), 0);
    }

    /// <summary>
    /// Quadratic when there's danger (danger / 8 + (danger * danger) / 1024), linear when it's negative (danger / 8).
    /// Formula yoinked from Sirius
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int AdjustKingDanger(int danger)
    {
        // The middlegame part of the packed score is a short
        danger = Math.Min(danger, MaxKingDanger);

        return (danger * (128 + Math.Max(danger, 0))) >> 10;
    }

    /// <summary>
    /// Number of squares of our king ring attacked by the enemy and not protected by our pawns, knights, bishops or rooks
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int WeakKingRingSquares(ref EvaluationContext evaluationContext, int kingSquare, int side, int oppositeSide)
    {
        Debug.Assert((uint)kingSquare < KingRing.Length);

        var offset = Utils.PieceOffset(side);
        var attacks = evaluationContext.Attacks;

        var protectedSquares = attacks[(int)Piece.P + offset]
            | attacks[(int)Piece.N + offset]
            | attacks[(int)Piece.B + offset]
            | attacks[(int)Piece.R + offset];

        var weakSquares = EvaluationTablesPinned.KingRing[kingSquare]
            & evaluationContext.AttacksBySide[oppositeSide]
            & (~protectedSquares);

        return weakSquares.CountBits();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int DoubledPawns(Bitboard sameSidePawns)
    {
        var packedBonus = 0;

        var doubledPawns = sameSidePawns & sameSidePawns.ShiftUp();
        while (doubledPawns.NotEmpty())
        {
            doubledPawns = doubledPawns.WithoutLS1B(out var pieceSquareIndex);
            Debug.Assert((uint)Constants.File(pieceSquareIndex) < DoubledPawnPenalty.Length);
            packedBonus += EvaluationTablesPinned.DoubledPawnPenalty[Constants.File(pieceSquareIndex)];
        }

        return packedBonus;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int PawnIslands(Bitboard whitePawns, Bitboard blackPawns)
    {
        var whiteIslandCount = CountPawnIslands(whitePawns);
        var blackIslandCount = CountPawnIslands(blackPawns);

        Debug.Assert((uint)whiteIslandCount < PawnIslandsBonus.Length);
        Debug.Assert((uint)blackIslandCount < PawnIslandsBonus.Length);
        return EvaluationTablesPinned.PawnIslandsBonus[whiteIslandCount] - EvaluationTablesPinned.PawnIslandsBonus[blackIslandCount];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static int CountPawnIslands(Bitboard pawns)
        {
            byte pawnFileBitboard = 0;

            while (pawns.NotEmpty())
            {
                pawns = pawns.WithoutLS1B(out var squareIndex);

                // Bitboard.SetBit equivalent but for byte instead of ulong
                pawnFileBitboard |= (byte)(1 << (squareIndex % 8));
            }

            int shifted = pawnFileBitboard << 1;

            // Treat shifted’s MSB as 0 implicitly
            int starts = pawnFileBitboard & (~shifted);

            return BitOperations.PopCount((uint)starts);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CalculateThreats(ref EvaluationContext evaluationContext)
    {
        // TODO: populate evaluationContext.DoubleAttacksBySide if ever needed

        var occupancy = OccupancyBitboards[(int)Side.Both];

        evaluationContext.AttacksBySide[(int)Side.White] |= AttacksBySide(evaluationContext.Attacks, (int)Side.White, occupancy);
        evaluationContext.AttacksBySide[(int)Side.Black] |= AttacksBySide(evaluationContext.Attacks, (int)Side.Black, occupancy);
    }

    /// <summary>
    /// <see cref="CalculateThreats(ref EvaluationContext)"/>, but only for the opposite side
    /// </summary>
    /// <returns>All the squares attacked by the opposite side</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Bitboard OppositeSideAttacks(ref EvaluationContext evaluationContext)
    {
        var oppositeSide = Utils.OppositeSide((int)_side);

        return evaluationContext.AttacksBySide[oppositeSide] = AttacksBySide(evaluationContext.Attacks, oppositeSide, OccupancyBitboards[(int)Side.Both]);
    }

    /// <summary>
    /// Populates <paramref name="attacks"/> by piece type of <paramref name="side"/>
    /// and returns all the squares attacked by that side
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Bitboard AttacksBySide(Bitboard* attacks, int side, Bitboard occupancy)
    {
        var offset = Utils.PieceOffset(side);

        var pawnAttacks = PieceBitboards[(int)Piece.P + offset].PawnAttacks((Side)side);
        attacks[(int)Piece.P + offset] = pawnAttacks;

        Bitboard knightAttacks = 0;
        var knights = PieceBitboards[(int)Piece.N + offset];
        while (knights.NotEmpty())
        {
            knights = knights.WithoutLS1B(out var square);
            knightAttacks |= Attacks.KnightAttacks[square];
        }
        attacks[(int)Piece.N + offset] = knightAttacks;

        Bitboard bishopAttacks = 0;
        var bishops = PieceBitboards[(int)Piece.B + offset];
        while (bishops.NotEmpty())
        {
            bishops = bishops.WithoutLS1B(out var square);
            bishopAttacks |= Attacks.BishopAttacks(square, occupancy);
        }
        attacks[(int)Piece.B + offset] = bishopAttacks;

        Bitboard rookAttacks = 0;
        var rooks = PieceBitboards[(int)Piece.R + offset];
        while (rooks.NotEmpty())
        {
            rooks = rooks.WithoutLS1B(out var square);
            rookAttacks |= Attacks.RookAttacks(square, occupancy);
        }
        attacks[(int)Piece.R + offset] = rookAttacks;

        Bitboard queenAttacks = 0;
        var queens = PieceBitboards[(int)Piece.Q + offset];
        while (queens.NotEmpty())
        {
            queens = queens.WithoutLS1B(out var square);
            queenAttacks |= Attacks.QueenAttacks(square, occupancy);
        }
        attacks[(int)Piece.Q + offset] = queenAttacks;

        var kingAttacks = Attacks.KingAttacks[PieceBitboards[(int)Piece.K + offset].GetLS1BIndex()];
        attacks[(int)Piece.K + offset] = kingAttacks;

        return pawnAttacks | knightAttacks | bishopAttacks | rookAttacks | queenAttacks | kingAttacks;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int RestrictedSquares(ref EvaluationContext evaluationContext, int side, int oppositeSide)
    {
        var oppositeSidePawnAttacks = evaluationContext.Attacks[(int)Piece.P + Utils.PieceOffset(oppositeSide)];
        var attacksBySide = evaluationContext.AttacksBySide;
        var doubleAttacksBySide = evaluationContext.DoubleAttacksBySide;

        var stronglyProtectedSquares = oppositeSidePawnAttacks
            | (doubleAttacksBySide[oppositeSide]
                & (~doubleAttacksBySide[side]));

        var restrictedSquares = attacksBySide[side]
            & attacksBySide[oppositeSide]
            & (~stronglyProtectedSquares);

        return RestrictedSquaresBonus * restrictedSquares.CountBits();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int Threats(ref EvaluationContext evaluationContext, Side side, int oppositeSide)
    {
        var occupancy = OccupancyBitboards[(int)Side.Both];
        var oppositeSideOffset = Utils.PieceOffset(oppositeSide);
        var oppositeSidePieces = OccupancyBitboards[oppositeSide];
        var oppositeSidePawnIndex = (int)Piece.P + oppositeSideOffset;
        int packedBonus = 0;

        var attacks = evaluationContext.Attacks;
        var attacksBySide = evaluationContext.AttacksBySide;
        var board = Board;

        // Equivalent to just attacks[oppositeSidePawnIndex] due to how it's currently used,
        // since ~attacksBySide[(int)side] is always false given we're evaluation threats
        var defendedSquares = attacks[oppositeSidePawnIndex]
            | (attacksBySide[oppositeSide] & ~attacksBySide[(int)side]);

        for (int i = (int)Piece.N; i <= (int)Piece.K; ++i)
        {
            var ourPiecesIndex = 6 + i - oppositeSideOffset;
            var threats = attacks[ourPiecesIndex] & oppositeSidePieces;

            var defended = threats & defendedSquares;
            while (defended.NotEmpty())
            {
                defended = defended.WithoutLS1B(out var square);
                var attackedPiece = board[square];

                Debug.Assert((uint)i < EvaluationTablesPinned.DefendedThreatsBonusByPiece.Length && (uint)(attackedPiece - oppositeSideOffset) < EvaluationTablesPinned.DefendedThreatsBonusByPiece[i].Length);
                packedBonus += EvaluationTablesPinned.DefendedThreatsBonus[(i * 8) + (attackedPiece - oppositeSideOffset)];
            }

            var undefended = threats & ~defendedSquares;
            while (undefended.NotEmpty())
            {
                undefended = undefended.WithoutLS1B(out var square);
                var attackedPiece = board[square];

                Debug.Assert((uint)i < EvaluationTablesPinned.UndefendedThreatsBonusByPiece.Length && (uint)(attackedPiece - oppositeSideOffset) < EvaluationTablesPinned.UndefendedThreatsBonusByPiece[i].Length);
                packedBonus += EvaluationTablesPinned.UndefendedThreatsBonus[(i * 8) + (attackedPiece - oppositeSideOffset)];
            }
        }

        // Pawn push threats
        var ourPawns = PieceBitboards[(int)Piece.p - oppositeSidePawnIndex];
        var theirPawns = PieceBitboards[oppositeSidePawnIndex];

        var nonPawnEnemies = oppositeSidePieces & ~theirPawns;
        var safeSquaresToPush = ~defendedSquares;

        var pushes = ~occupancy & ourPawns.PawnPush(side);

        // Double pushes
        Debug.Assert((uint)(side == Side.White ? (int)BoardSquare.a3 : (int)BoardSquare.a6) < Masks.RankMasks.Length);
        var thirdRank = EvaluationTablesPinned.RankMasks[side == Side.White ? (int)BoardSquare.a3 : (int)BoardSquare.a6];
        var doublePushes = ~occupancy & (pushes & thirdRank).PawnPush(side);
        pushes |= doublePushes;

        var safePushes = pushes & safeSquaresToPush;
        var pushThreats = safePushes.PawnAttacks(side) & nonPawnEnemies;

        packedBonus += PawnPushThreatBonus * pushThreats.CountBits();

        // Passed pawn pushes
        while (safePushes.NotEmpty())
        {
            safePushes = safePushes.WithoutLS1B(out var safePush);
            var isWhite = side == Side.White;
            Debug.Assert((uint)safePush < (isWhite ? Masks.WhitePassedPawnMasks : Masks.BlackPassedPawnMasks).Length);
            var passedPawnMask = isWhite ? EvaluationTablesPinned.WhitePassedPawnMasks[safePush] : EvaluationTablesPinned.BlackPassedPawnMasks[safePush];

            if ((passedPawnMask & theirPawns).Empty())
            {
                var rank = isWhite ? Constants.Rank(safePush) : 7 - Constants.Rank(safePush);
                Debug.Assert((uint)rank < PassedPawnPushBonus.Length);
                packedBonus += EvaluationTablesPinned.PassedPawnPushBonus[rank];
            }
        }

        return packedBonus;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Bitboard SafeCheckSquares(ref EvaluationContext evaluationContext, int side, int oppositeSide)
    {
        var oppositeSideOffset = Utils.PieceOffset(oppositeSide);

        var attacks = evaluationContext.Attacks;
        var doubleAttacksBySide = evaluationContext.DoubleAttacksBySide;

        var onlyAttackedByKingOrQueen = (attacks[(int)Piece.K + oppositeSideOffset] | attacks[(int)Piece.Q + oppositeSideOffset])
            & ~doubleAttacksBySide[oppositeSide];

        return (~OccupancyBitboards[side])
            & ((~evaluationContext.AttacksBySide[oppositeSide])
                | (onlyAttackedByKingOrQueen & doubleAttacksBySide[side]));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int Checks(ref EvaluationContext evaluationContext, int side, int oppositeSide)
    {
        int packedBonus = 0;
        int danger = 0;

        var offset = Utils.PieceOffset(side);
        var occupancy = OccupancyBitboards[(int)Side.Both];

        var oppositeSideKingSquare = PieceBitboards[(int)Piece.k - offset].GetLS1BIndex();
        var safeSquares = SafeCheckSquares(ref evaluationContext, side, oppositeSide);

        var bishopAttacks = Attacks.BishopAttacks(oppositeSideKingSquare, occupancy);
        var rookAttacks = Attacks.RookAttacks(oppositeSideKingSquare, occupancy);

        var attacks = evaluationContext.Attacks;

        Debug.Assert((uint)oppositeSideKingSquare < BoardLength);

        packedBonus += CheckBonus((int)Piece.N, attacks[(int)Piece.N + offset] & Attacks.KnightAttacks[oppositeSideKingSquare], safeSquares, ref danger);
        packedBonus += CheckBonus((int)Piece.B, attacks[(int)Piece.B + offset] & bishopAttacks, safeSquares, ref danger);
        packedBonus += CheckBonus((int)Piece.R, attacks[(int)Piece.R + offset] & rookAttacks, safeSquares, ref danger);
        packedBonus += CheckBonus((int)Piece.Q, attacks[(int)Piece.Q + offset] & Attacks.QueenAttacks(rookAttacks, bishopAttacks), safeSquares, ref danger);

        evaluationContext.IncreaseEnemyKingDanger(side, danger);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static int CheckBonus(int piece, Bitboard checks, Bitboard safeSquares, ref int danger)
        {
            var checksCount = checks.CountBits();

            var safeChecksCount = (checks & safeSquares).CountBits();
            var unsafeChecksCount = checksCount - safeChecksCount;

            Debug.Assert((uint)piece < SafeCheckBonus.Length);
            Debug.Assert((uint)piece < UnsafeCheckBonus.Length);
            Debug.Assert((uint)piece < KingDangerSafeCheck.Length);
            Debug.Assert((uint)piece < KingDangerUnsafeCheck.Length);
            danger += (EvaluationTablesPinned.KingDangerSafeCheck[piece] * safeChecksCount) + (EvaluationTablesPinned.KingDangerUnsafeCheck[piece] * unsafeChecksCount);

            return (EvaluationTablesPinned.SafeCheckBonus[piece] * safeChecksCount) + (EvaluationTablesPinned.UnsafeCheckBonus[piece] * unsafeChecksCount);
        }

        return packedBonus;
    }

    /// <summary>
    /// Scales <paramref name="eval"/> with <paramref name="movesWithoutCaptureOrPawnMove"/>, so that
    /// an eval with 100 halfmove counter is half of the value of one with 0 halfmove counter
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ScaleEvalWith50MovesDrawDistance(int eval, int movesWithoutCaptureOrPawnMove) =>
        eval * (200 - movesWithoutCaptureOrPawnMove) / 200;

    /// <summary>
    /// If the pawn is in A or H files, the defending king reaches the corner/queening square or adjacent squares
    /// and the bishop is of the opposite color of the queening square, it's a draw.
    /// This method also takes into account the relative distance to the corner of both kings:
    /// if the defending one is closer enough, it's also a draw.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool IsBishopPawnDraw(int winningSideOffset)
    {
        var pawns = PieceBitboards[(int)Piece.P + winningSideOffset];

        bool hasAFilePawn = (pawns & Constants.AFile).NotEmpty();
        bool hasHFilePawn = (pawns & Constants.HFile).NotEmpty();

        // We filtered by Constants.NotAorH == 0 earlier, now we check that only one of those files has pawns
        if (hasAFilePawn == hasHFilePawn)
        {
            return false;
        }

        // 1 if black is winning
        var inverseWinningSide = winningSideOffset >> 2;

        const int whiteBlackDiff = (int)BoardSquare.a1 - (int)BoardSquare.a8;

        var promotionCornerSquare =
            (hasAFilePawn
                ? (int)BoardSquare.a8
                : (int)BoardSquare.h8)
            + (inverseWinningSide * whiteBlackDiff);

        var defendingKingSquare = PieceBitboards[(int)Piece.k - winningSideOffset].GetLS1BIndex();

        // Not in the corner or adjacent squares
        Debug.Assert((uint)defendingKingSquare < Constants.ChebyshevDistance.Length && (uint)promotionCornerSquare < Constants.ChebyshevDistance[defendingKingSquare].Length);
        if (EvaluationTablesPinned.ChebyshevDistance[(defendingKingSquare * 64) + promotionCornerSquare] > 1)
        {
            return false;
        }

        var bishopSquare = PieceBitboards[(int)Piece.B + winningSideOffset].GetLS1BIndex();

        return BoardSquareExtensions.DifferentColor(bishopSquare, promotionCornerSquare);
    }
}
