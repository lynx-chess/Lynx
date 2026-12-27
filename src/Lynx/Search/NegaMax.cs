#pragma warning disable S1192 // String literals should not be duplicated - it's assertion message strings
#pragma warning disable CA1068 // CancellationToken parameters must come last - when too many params, CT being one of the last ones causes unwanted zeroing, see https://github.com/lynx-chess/Lynx/pull/2860

using Lynx.Model;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Lynx;

public sealed partial class Engine
{
    /// <summary>
    /// NegaMax algorithm implementation using alpha-beta pruning and quiescence search
    /// </summary>
    /// <param name="alpha">
    /// Best score the Side to move can achieve, assuming best play by the opponent.
    /// </param>
    /// <param name="beta">
    /// Best score Side's to move's opponent can achieve, assuming best play by Side to move.
    /// </param>
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe int NegaMax(CancellationToken cancellationToken, int depth, int ply, int alpha, int beta, bool cutnode,
        bool parentWasNullMove = false, bool isVerifyingSE = false)
    {
        var position = Game.CurrentPosition;

        Debug.Assert(depth >= 0 || !position.IsInCheck(), "Assertion failed", "Current check extension impl won't work otherwise");

        Span<Bitboard> buffer = stackalloc Bitboard[EvaluationContext.RequiredBufferSize];
        var evaluationContext = new EvaluationContext(buffer);

        // Prevents runtime failure in case depth is increased due to check extension, since we're using ply when calculating pvTable index,
        if (ply >= Configuration.EngineSettings.MaxDepth)
        {
            if (IsMainEngine)
            {
                _logger.Debug("[#{EngineId}] Max depth {Depth} reached - position {FEN}",
                    _id, Configuration.EngineSettings.MaxDepth, position.FEN(Game.HalfMovesWithoutCaptureOrPawnMove));
            }
#if MULTITHREAD_DEBUG
            else
            {
                _logger.Trace("[#{EngineId}] Max depth {Depth} reached - position {FEN}",
                _id, Configuration.EngineSettings.MaxDepth, position.FEN(Game.HalfMovesWithoutCaptureOrPawnMove));
            }
#endif
            return position.StaticEvaluation(Game.HalfMovesWithoutCaptureOrPawnMove, _pawnEvalTable, ref evaluationContext).Score;
        }

        _maxDepthReached.Pointer[ply] = ply;

        cancellationToken.ThrowIfCancellationRequested();

        var pvIndex = PVTable.Indexes[ply];
        var nextPvIndex = PVTable.Indexes[ply + 1];
        _pVTable.Pointer[pvIndex] = _defaultMove;   // Nulling the first value before any returns

        bool isRoot = ply == 0;
        bool pvNode = beta - alpha > 1;
        int depthExtension = 0;

        TTProbeResult ttEntry;
        bool ttWasPv;

        bool realttHit = false;
        bool ttHit = false;
        bool ttEntryHasBestMove = false;
        bool ttMoveIsCapture = false;

        Debug.Assert(!pvNode || !cutnode);

        if (!isRoot)
        {
            // 🔍 Upcoming repetition detection using Cuckoo
            // If there is a move that draws by repetition, the draw score is a lower bound of the score
            if (alpha < EvaluationConstants.DrawScore && Game.HasUpcomingRepetition())
            {
                alpha = EvaluationConstants.DrawScore;
                if (alpha >= beta)
                {
                    if (!position.IsInCheck())
                    {
                        var actualStaticEval = position.StaticEvaluation(Game.HalfMovesWithoutCaptureOrPawnMove, _pawnEvalTable, ref evaluationContext).Score;
                        actualStaticEval = CorrectStaticEvaluation(position, actualStaticEval);

                        UpdateCorrectionHistory(position, alpha - actualStaticEval, depth);
                    }

                    return alpha;
                }
            }

            realttHit = _tt.ProbeHash(position, Game.HalfMovesWithoutCaptureOrPawnMove, ply, out ttEntry);
            var ttNodeType = ttEntry.NodeType;

            ttHit = realttHit && ttNodeType != NodeType.Unknown;

            ttWasPv = ttEntry.WasPv;
            ttEntryHasBestMove = ttHit && ttEntry.BestMove != default;

            // TT cutoffs
            if (!isVerifyingSE && ttHit && ttEntry.Depth >= depth)
            {
                var ttScore = ttEntry.Score;

                if (ttNodeType == NodeType.Exact
                    || (ttNodeType == NodeType.Alpha && ttScore <= alpha)
                    || (ttNodeType == NodeType.Beta && ttScore >= beta))
                {
                    if (!pvNode)
                    {
                        return ttScore;
                    }

                    // In PV nodes, instead of the cutoff we reduce the depth
                    // Suggested by Calvin author, originally from Motor
                    // I had to add the not-in-check guard
                    if (!position.IsInCheck())
                    {
                        --depthExtension;
                    }
                }
                else if (!pvNode
                    && depth <= Configuration.EngineSettings.TTHit_NoCutoffExtension_MaxDepth
                    && ply < depth * 4) // To avoid weird search explosions, see HighSeldepthAtDepth2 test. Patch suggested by Sirius author
                {
                    // Extension idea from Stormphrax
                    ++depthExtension;
                }
            }

            ttMoveIsCapture = ttEntryHasBestMove && position.Board[((int)ttEntry.BestMove).TargetSquare()] != (int)Piece.None;
        }
        else
        {
            bool ttEntryHasBestMoveAtRoot = _tt.ProbeHash(position, Game.HalfMovesWithoutCaptureOrPawnMove, ply, out var rootTTEntry)
                && rootTTEntry.NodeType != NodeType.Unknown
                && rootTTEntry.BestMove != default;

            var rootBestMove = ttEntryHasBestMoveAtRoot
                ? rootTTEntry.BestMove
                : default;

            // The move that was the best of this PV line in the previous depth is the one to search first.
            // For lines other than the first one, the TT move is the best move of a previous PV line, which will be excluded
            if (_multiPV > 1)
            {
                var previousLineRootMove = _rootMoves[_pvIndex];

                if (previousLineRootMove.Score != RootMove.DefaultScore)
                {
                    rootBestMove = (ShortMove)previousLineRootMove.Move;
                }
                else if (_pvIndex > 0)
                {
                    Debug.Assert(
                        Configuration.EngineSettings.Threads != 1
                        || rootBestMove == default
                        || _rootMoves[0.._pvIndex].Select(r => (ShortMove)r.Move).Contains(rootBestMove));

                    rootBestMove = default;
                }
            }

            // Root: TT best move only used for move ordering, no TT cutoffs nor singular extensions
            ttEntry = rootBestMove != default
                ? new TTProbeResult(EvaluationConstants.NoScore, rootBestMove, NodeType.Unknown, EvaluationConstants.NoScore, 0, wasPv: false)
                : default;

            ttWasPv = false;
        }

        // 🔍 Internal iterative reduction (IIR)
        // If this position isn't found in TT, it has never been searched before,
        // so the search will be potentially expensive.
        // Therefore, we search with reduced depth for now, expecting to record a TT move
        // which we'll be able to use later for the full depth search
        if (depth >= Configuration.EngineSettings.IIR_MinDepth
            && (!ttEntryHasBestMove))
        {
            --depthExtension;
        }

        var ttPv = pvNode || ttWasPv;

        // 🔍 Improving heuristic: the current position has a better static evaluation than
        // the previous evaluation from the same side (ply - 2).
        // When true, we can:
        // - Prune more aggressively when evaluation is too high: current position is even getter
        // - Prune less aggressively when evaluation is low low: uncertainty on how bad the position really is
        bool improving = false;

        // From Potential
        double improvingRate = 0;

        bool isInCheck = position.IsInCheck();
        int rawStaticEval, staticEval;
        int phase = int.MaxValue;

        ref var stack = ref Game.Stack(ply);
        stack.DoubleExtensions = Game.ReadDoubleExtensionsFromStack(ply - 1);

        if (isInCheck && !isVerifyingSE)
        {
            ++depthExtension;
        }

        if (depth + depthExtension <= 0)
        {
            var localOppositeSideAttacks = evaluationContext.AttacksBySide[Utils.OppositeSide((int)position.Side)];
            if (MoveGenerator.CanGenerateAtLeastAValidMove(position, localOppositeSideAttacks))
            {
                return QuiescenceSearch(cancellationToken, ply, alpha, beta, pvNode);
            }

            var finalPositionEvaluation = Position.EvaluateFinalPosition(ply, isInCheck);
            _tt.RecordHash(position, Game.HalfMovesWithoutCaptureOrPawnMove, finalPositionEvaluation, depth, ply, finalPositionEvaluation, NodeType.Exact, ttPv);

            return finalPositionEvaluation;
        }

        if (!isInCheck && !isVerifyingSE)
        {
            var ttNodeType = ttEntry.NodeType;
            var ttScore = ttEntry.Score;

            if (realttHit)
            {
                Debug.Assert(ttEntry.StaticEval != EvaluationConstants.NoScore);
                Debug.Assert(ttEntry.Score != EvaluationConstants.NoScore || ttEntry.NodeType == NodeType.Unknown);

                rawStaticEval = ttEntry.StaticEval;
                staticEval = CorrectStaticEvaluation(position, rawStaticEval);
                phase = position.Phase();
                position.CalculateThreats(ref evaluationContext);
            }
            else
            {
                (rawStaticEval, phase) = position.StaticEvaluation(Game.HalfMovesWithoutCaptureOrPawnMove, _pawnEvalTable, ref evaluationContext);
                _tt.SaveStaticEval(position, Game.HalfMovesWithoutCaptureOrPawnMove, rawStaticEval, ttPv);
                staticEval = CorrectStaticEvaluation(position, rawStaticEval);
            }

            stack.StaticEval = staticEval;

            if (ply >= 2)
            {
                var evalDiff = staticEval - Game.ReadStaticEvalFromStack(ply - 2);
                improving = evalDiff >= 0;
                improvingRate = evalDiff / (double)Configuration.EngineSettings.ImprovingRate;
            }

            var ttCorrectedStaticEval = staticEval;

            // From smol.cs
            // ttEvaluation can be used as a better positional evaluation:
            // If the score is outside what the current bounds are, but it did match flag and depth,
            // then we can trust that this score is more accurate than the current static evaluation,
            // and we can update our static evaluation for better accuracy in pruning
            if (ttHit && ttNodeType != (ttScore > staticEval ? NodeType.Alpha : NodeType.Beta))
            {
                ttCorrectedStaticEval = ttScore;
            }

            // Fail-high pruning (moves with high scores) - prune more when improving
            if (!pvNode)
            {
                if (depth <= Configuration.EngineSettings.RFP_MaxDepth)
                {
                    // 🔍 Reverse Futility Pruning (RFP) - https://www.chessprogramming.org/Reverse_Futility_Pruning
                    // Return formula by Ciekce, instead of just returning static eval
                    // Improving impl. based on Potential's
                    var rfpMargin = improving
                        ? Configuration.EngineSettings.RFP_Improving_Margin * (depth - 1)
                        : Configuration.EngineSettings.RFP_NotImproving_Margin * depth;

                    rfpMargin += Configuration.EngineSettings.RFP_Quadratic * depth * depth;

                    // RFP_ImprovingFactor should be tuned if improvingRate is ever used for something else
                    var improvingFactor = improvingRate * (Configuration.EngineSettings.RFP_ImprovingFactor * depth);

                    var rfpThreshold = rfpMargin + improvingFactor;

                    if (ttCorrectedStaticEval - rfpThreshold >= beta)
                    {
#pragma warning disable S3949 // Calculations should not overflow - value is being set at the beginning of the else if (!pvNode)
                        return (Math.Abs(ttCorrectedStaticEval) < EvaluationConstants.PositiveCheckmateDetectionLimit
                            && Math.Abs(beta) < EvaluationConstants.PositiveCheckmateDetectionLimit)
                            ? (ttCorrectedStaticEval + beta) / 2
                            : ttCorrectedStaticEval;
#pragma warning restore S3949 // Calculations should not overflow
                    }

                    // 🔍 Razoring - Strelka impl (CPW) - https://www.chessprogramming.org/Razoring#Strelka
                    if (depth <= Configuration.EngineSettings.Razoring_MaxDepth)
                    {
                        var score = staticEval + Configuration.EngineSettings.Razoring_Depth1Bonus;

                        if (score < beta)               // Static evaluation + bonus indicates fail-low node
                        {
                            if (depth == 1)
                            {
                                // Pawnocchio idea: no need to run QSearch when the eval is already corrected by the TT score,
                                // that corrected eval is at least as good as QSearch result would be
                                var qSearchScore = ttCorrectedStaticEval != staticEval
                                    ? ttCorrectedStaticEval
                                    : QuiescenceSearch(cancellationToken, ply, alpha, beta, pvNode);

                                return qSearchScore > score
                                    ? qSearchScore
                                    : score;
                            }

                            score += Configuration.EngineSettings.Razoring_NotDepth1Bonus;

                            if (score < beta)               // Static evaluation indicates fail-low node
                            {
                                var qSearchScore = QuiescenceSearch(cancellationToken, ply, alpha, beta, pvNode);
                                if (qSearchScore < beta)    // Quiescence score also indicates fail-low node
                                {
                                    return qSearchScore > score
                                        ? qSearchScore
                                        : score;
                                }
                            }
                        }
                    }
                }

                var staticEvalBetaDiff = ttCorrectedStaticEval - beta;

                // 🔍 Null Move Pruning (NMP) - our position is so good that we can potentially afford giving our opponent a double move and still remain ahead of beta
                if (depth >= Configuration.EngineSettings.NMP_MinDepth
                    && staticEvalBetaDiff >= 0
                    && staticEvalBetaDiff >= Configuration.EngineSettings.NMP_Margin_Constant - (Configuration.EngineSettings.NMP_Margin_Linear * depth)
                    && !parentWasNullMove
                    && phase > 2   // Zugzwang risk reduction: pieces other than pawn presents
                    && (ttNodeType != NodeType.Alpha || ttScore >= beta))   // TT suggests NMP will fail: entry must not be a fail-low entry with a score below beta - Stormphrax and Ethereal
                {
                    var nmpReduction = Configuration.EngineSettings.NMP_BaseDepthReduction + (depth / Configuration.EngineSettings.NMP_DepthDivisor);

                    var gameState = position.MakeNullMove();

                    stack.Move = MoveExtensions.NullMove;
                    var previousNullMovePointer = Game.AddNullMoveToPositionHashHistory(position.UniqueIdentifier);

                    var nmpScore = -NegaMax(cancellationToken, depth - 1 - nmpReduction, ply + 1, -beta, -beta + 1, !cutnode, parentWasNullMove: true);

                    Game.RemoveNullMoveFromPositionHashHistory(previousNullMovePointer);
                    position.UnMakeNullMove(gameState);

                    if (nmpScore >= beta)
                    {
                        if (Math.Abs(nmpScore) < EvaluationConstants.PositiveCheckmateDetectionLimit)
                        {
                            return nmpScore;
                        }

                        // Avoid returning unproven null move checkmate scores unless beta is a checkmate score itself
                        // Otherwise, returning arbitrary bounds (i.e. widened aspiration window ones) can end up in the TT
                        if (Math.Abs(beta) > EvaluationConstants.PositiveCheckmateDetectionLimit)
                        {
                            return beta;
                        }
                    }
                }

                // 🔍 Probcut - we seek a beta cutoff with reduced effort, by attempting a QSearch + reduced depth search on captures and see if that beats beta by a decent margin
                var probCutBeta = beta + Configuration.EngineSettings.Probcut_BetaMargin;

                if (depth >= Configuration.EngineSettings.Probcut_MinDepth
                    && Math.Abs(beta) < EvaluationConstants.PositiveCheckmateDetectionLimit
                    && !(ttHit && ttEntry.Depth > depth - Configuration.EngineSettings.Probcut_DepthReduction
                            && ttScore < probCutBeta))
                {
                    var localPppositeSide = Utils.OppositeSide((int)position.Side);
                    var localOppositeSideAttacks = evaluationContext.AttacksBySide[localPppositeSide];
                    var localOppositeSideAttacksByPiece = evaluationContext.Attacks + Utils.PieceOffset(localPppositeSide);

                    var probCutScore = ProbCut(cancellationToken, position, depth, ply, probCutBeta, staticEval, rawStaticEval, ttPv, cutnode, ttEntry.BestMove,
                        localOppositeSideAttacks, localOppositeSideAttacksByPiece);

                    if (probCutScore != EvaluationConstants.NoScore)
                    {
                        return probCutScore;
                    }
                }
            }
        }
        else
        {
            (rawStaticEval, _) = position.StaticEvaluation(Game.HalfMovesWithoutCaptureOrPawnMove, _pawnEvalTable, ref evaluationContext);
            staticEval = CorrectStaticEvaluation(position, rawStaticEval);

            if (!ttHit)
            {
                _tt.SaveStaticEval(position, Game.HalfMovesWithoutCaptureOrPawnMove, rawStaticEval, ttPv);
            }
        }

        Debug.Assert(depth >= 0, "Assertion failed", "QSearch should have been triggered");

        var ttBestMove = ttEntry.BestMove;

        var oppositeSide = Utils.OppositeSide((int)position.Side);
        var oppositeSideAttacks = evaluationContext.AttacksBySide[oppositeSide];
        var oppositeSideAttacksByPiece = evaluationContext.Attacks + Utils.PieceOffset(oppositeSide);

        var nodeType = NodeType.Alpha;
        int bestScore = EvaluationConstants.MinEval;
        Move? bestMove = null;
        bool isAnyMoveValid = false;

        Span<Move> visitedMoves = stackalloc Move[Constants.MaxNumberOfLegalMovesInAPosition];
        ref var visitedMovesRef = ref MemoryMarshal.GetReference(visitedMoves);
        int visitedMovesCounter = 0;

        Move* moves = stackalloc Move[Constants.MaxNumberOfPseudolegalMovesInAPosition];
        int* moveScores = stackalloc int[Constants.MaxNumberOfPseudolegalMovesInAPosition];

        var movePicker = new MovePicker(position, ttBestMove, oppositeSideAttacks, oppositeSideAttacksByPiece, ply, moves, moveScores, Constants.MaxNumberOfPseudolegalMovesInAPosition, isInCheck: isInCheck, capturesOnly: false);

        while (movePicker.TryGetNext(this, position, out var move, out var moveScore))
        {
            var isBestMove = (ShortMove)move == ttBestMove;
            if (isVerifyingSE && isBestMove)
            {
                continue;
            }

            if (isRoot)
            {
                if (_multiPV > 1 && WasSearchedAsRootMove(move))
                {
                    continue;
                }

                if (_searchMoves.Length > 0 && !IsSearchMove(move))
                {
                    continue;
                }
            }

            var piece = move.Piece();
            var capturedPiece = move.CapturedPiece();
            var isCapture = capturedPiece != (int)Piece.None;
            var targetSquare = move.TargetSquare();

            int quietHistory = !isCapture
                ? (QuietHistoryEntry(move, oppositeSideAttacks)
                    + ContinuationHistoryEntry(piece, targetSquare, ply))
                : 0;

            // If we prune while getting checkmated, we risk not finding any move and having an empty PV
            bool isNotGettingCheckmated = bestScore > EvaluationConstants.NegativeCheckmateDetectionLimit;

            // Fail-low pruning (moves with low scores) - prune less when improving
            // LMP, HP and FP can happen either before after MakeMove
            // PVS SEE pruning needs to happen before MakeMove in a make-unmake framework (it needs original position)
            if (visitedMovesCounter > 0
                && !pvNode
                && !isInCheck
                && isNotGettingCheckmated
                && moveScore < EvaluationConstants.PromotionMoveScoreValue) // Quiet or bad capture
            {
                // 🔍 Late Move Pruning (LMP) - all quiet moves can be pruned
                // after searching the first few given by the move ordering algorithm
                if (visitedMovesCounter >= Configuration.EngineSettings.LMP_BaseMovesToTry + (Configuration.EngineSettings.LMP_MovesDepthMultiplier * depth * (improving ? 2 : 1))) // Based on formula suggested by Antares
                {
                    break;
                }

                // 🔍 History pruning -  all quiet moves can be pruned
                // once we find one with a history score too low
                if (!isCapture
                    && depth < Configuration.EngineSettings.HistoryPruning_MaxDepth    // TODO use LMR depth
                    && quietHistory < Configuration.EngineSettings.HistoryPruning_Margin * (depth - 1))
                {
                    break;
                }

                // 🔍 Futility Pruning (FP) - all quiet moves can be pruned
                // once it's considered that they don't have potential to raise alpha
                var futilityValue = staticEval
                    + Configuration.EngineSettings.FP_Margin
                    + (Configuration.EngineSettings.FP_DepthScalingFactor * depth)
                    + (isCapture ? 0 : quietHistory / Configuration.EngineSettings.FP_HistoryDivisor);

                if (depth <= Configuration.EngineSettings.FP_MaxDepth
                    && futilityValue <= alpha)
                {
                    break;
                }

                // 🔍 PVS SEE pruning
                if (isCapture)
                {
                    var threshold = Configuration.EngineSettings.PVS_SEE_Threshold_Noisy * depth * depth;

                    if (!SEE.IsGoodCapture(position, move, threshold))
                    {
                        continue;
                    }
                }
                else
                {
                    var threshold = Configuration.EngineSettings.PVS_SEE_Threshold_Quiet * depth;

                    if (!SEE.HasPositiveScore(position, move, threshold))
                    {
                        continue;
                    }
                }
            }

            var nextHalfMovesCounter = (isCapture || piece == (int)Piece.P || piece == (int)Piece.p)
                ? 0
                : Game.HalfMovesWithoutCaptureOrPawnMove + 1;

            _tt.PrefetchTTEntry(position.NextUniqueIdentifier(move), nextHalfMovesCounter);

            var gameState = position.MakeMove(move);

            if (!position.WasProduceByAValidMove())
            {
                position.UnmakeMove(move, gameState);
                continue;
            }

            PrefetchPawnEvalEntry(position);

            int singularDepthExtensions = 0;

            // 🔍 Singular extensions (SE) - extend TT move when it looks better than every other move
            // We check if that's the case by doing a reduced-depth search, excluding TT move and with
            // zero-depth search (using TT score-based alpha/beta values).
            // If that search fails low, the move is 'singular' (very good) and therefore we extend it
            if (
                //!isVerifyingSE        // Implicit, otherwise the move would have been skipped already
                isBestMove      // Ensures TT hit (otherwise there wouldn't be a TT move)
                && depth >= Configuration.EngineSettings.SE_MinDepth    // This implis !isRoot
                && ttEntry.Depth + Configuration.EngineSettings.SE_TTDepthOffset >= depth
                && Math.Abs(ttEntry.Score) < EvaluationConstants.PositiveCheckmateDetectionLimit
                && ttEntry.NodeType != NodeType.Alpha
                && ply < 3 * depth      // Preventing search explosions
                                        // Guarding against TT score values close to checkmate scores (caused by aspiration windows limits), which can cause false mate reporting (very high/low mate values)
                && ttEntry.Score > EvaluationConstants.NegativeCheckmateDetectionLimit + Configuration.EngineSettings.SE_TTScore_Margin)
            {
                position.UnmakeMove(move, gameState);

                var verificationDepth = (depth - 1) / 2;    // TODO tune?
                var singularBeta = ttEntry.Score - (depth * Configuration.EngineSettings.SE_DepthMultiplier);

                // No longer PV - Potential author idea
                if (ttPv && !pvNode)
                {
                    singularBeta -= Configuration.EngineSettings.SE_NoPV;
                }

                Debug.Assert(singularBeta > EvaluationConstants.NegativeCheckmateDetectionLimit);

                var singularScore = NegaMax(cancellationToken, verificationDepth, ply, singularBeta - 1, singularBeta, cutnode, isVerifyingSE: true);

                // Singular extension
                if (singularScore < singularBeta)
                {
                    ++singularDepthExtensions;

                    // Double extension
                    if (!pvNode
                        && singularScore + Configuration.EngineSettings.SE_DoubleExtensions_Margin < singularBeta
                        && stack.DoubleExtensions <= Configuration.EngineSettings.SE_DoubleExtensions_Max)
                    {
                        ++singularDepthExtensions;
                        ++stack.DoubleExtensions;

                        // Low depth extension - extending all moves
                        if (depth <= Configuration.EngineSettings.SE_LowDepthExtension)
                        {
                            ++depth;
                        }
                    }
                }
                // Multicut
#pragma warning disable MA0071 // Avoid using redundant else
                else if (singularScore >= beta && Math.Abs(singularScore) < EvaluationConstants.PositiveCheckmateDetectionLimit)
                {
                    return singularScore;
                }
                // Negative extension
                else if (ttEntry.Score >= beta)
                {
                    --singularDepthExtensions;
                }
                else if (cutnode)
                {
                    singularDepthExtensions -= 2;
                }

#pragma warning restore MA0071 // Avoid using redundant else

                gameState = position.MakeMove(move);
            }

            var previousNodes = _nodes;
            Unsafe.Add(ref visitedMovesRef, visitedMovesCounter) = move;

            ++_nodes;
            isAnyMoveValid = true;

            PrintPreMove(position, ply, move);

            // Before making a move
            var oldHalfMovesWithoutCaptureOrPawnMove = Game.HalfMovesWithoutCaptureOrPawnMove;
            var canBeRepetition = Game.Update50movesRule(move);
            Game.AddToPositionHashHistory(position.UniqueIdentifier);
            stack.Move = move;

            int score = 0;

            if (canBeRepetition && (Game.IsThreefoldRepetition(ply) || Game.Is50MovesRepetition()))
            {
                score = EvaluationConstants.DrawScore;

                // We don't need to evaluate further down to know it's a draw.
                // Since we won't be evaluating further down, we need to clear the PV table because those moves there
                // don't belong to this line and if this move were to beat alpha, they'd incorrectly copied to pv line.
                Array.Clear(_pVTable.Array, nextPvIndex, _pVTable.Length - nextPvIndex);
            }
            else
            {
                bool isCutNode = !pvNode && !cutnode;   // Linter 'simplification' of pvNode ? false : !cutnode

                var newDepth = depth + depthExtension - 1 + singularDepthExtensions;

                // 🔍 Late Move Reduction (LMR) - search with reduced depth
                // Impl. based on Ciekce (Stormphrax) and Martin (Motor) advice, and Stormphrax & Akimbo implementations
                if (visitedMovesCounter >= 1)
                {
                    int reduction = 0;

                    if (isNotGettingCheckmated)
                    {
                        var isRootExtraReduction = isRoot ? 2 : 0;

                        if (depth >= Configuration.EngineSettings.LMR_MinDepth
                            && visitedMovesCounter >=
                                (pvNode
                                    ? Configuration.EngineSettings.LMR_MinFullDepthSearchedMoves_PV + isRootExtraReduction
                                    : Configuration.EngineSettings.LMR_MinFullDepthSearchedMoves_NonPV + isRootExtraReduction))
                        {
                            if (isCapture)
                            {
                                reduction = SearchTablesPinned.NoisyLMRReduction(depth, visitedMovesCounter)
                                    - (EvaluationConstants.LMRScaleFactor * CaptureHistoryEntry(piece, move.TargetSquare(), capturedPiece) / Configuration.EngineSettings.LMR_History_Divisor_Noisy);
                            }
                            else
                            {
                                reduction = SearchTablesPinned.QuietLMRReduction(depth, visitedMovesCounter)
                                    + Configuration.EngineSettings.LMR_Quiet    // Quiet LMR
                                    - (EvaluationConstants.LMRScaleFactor * quietHistory / Configuration.EngineSettings.LMR_History_Divisor_Quiet);
                            }

                            if (!improving)
                            {
                                reduction += Configuration.EngineSettings.LMR_Improving;
                            }

                            if (cutnode)
                            {
                                reduction += Configuration.EngineSettings.LMR_Cutnode;
                            }

                            if (!ttPv)
                            {
                                reduction += Configuration.EngineSettings.LMR_TTPV;
                            }

                            if (ttMoveIsCapture)    // Move isn't a capture but TT move is
                            {
                                reduction += Configuration.EngineSettings.LMR_TTCapture;
                            }

                            if (pvNode)
                            {
                                reduction -= Configuration.EngineSettings.LMR_PVNode;
                            }

                            if (position.IsInCheck())   // i.e. move gives check
                            {
                                reduction -= Configuration.EngineSettings.LMR_InCheck;
                            }

                            if (Math.Abs(staticEval - rawStaticEval) >= Configuration.EngineSettings.LMR_Corrplexity_Delta)
                            {
                                reduction -= Configuration.EngineSettings.LMR_Corrplexity;
                            }

                            reduction /= EvaluationConstants.LMRScaleFactor;
                        }

                        // 🔍 Static Exchange Evaluation (SEE) reduction
                        // Bad captures are reduced more
                        // Last attempt to move it inside of LMR conditions was https://github.com/lynx-chess/Lynx/pull/1589
                        if (!isInCheck
                            && moveScore < EvaluationConstants.PromotionMoveScoreValue
                            && moveScore >= EvaluationConstants.BadCaptureMoveBaseScoreValue)
                        {
                            reduction += Configuration.EngineSettings.SEE_BadCaptureReduction;
                        }

                        // Don't allow LMR to drop into qsearch or increase the depth: min depth 1
                        // (depth - 1) - depth + 2 = 1, min depth we want
                        // newDepth - newDepth + 1 = 1, min depth we want
                        reduction = Math.Max(0, Math.Min(reduction, newDepth - 1));
                    }

                    var reducedDepth = newDepth - reduction;

                    // Search with reduced depth and zero window
                    score = -NegaMax(cancellationToken, reducedDepth, ply + 1, -alpha - 1, -alpha, cutnode: true);

                    // 🔍 Principal Variation Search (PVS)
                    if (score > alpha && newDepth > reducedDepth)
                    {
                        // Optimistic search, validating that the rest of the moves are worse than bestmove.
                        // It should produce more cutoffs and therefore be faster.
                        // https://web.archive.org/web/20071030220825/http://www.brucemo.com/compchess/programming/pvs.htm

                        var deeper = score > bestScore + Configuration.EngineSettings.LMR_DeeperBase + (Configuration.EngineSettings.LMR_DeeperDepthMultiplier * depth);
                        var shallower = score < bestScore + depth;

                        if (deeper && !shallower && newDepth < Configuration.EngineSettings.MaxDepth)
                        {
                            ++newDepth;
                        }
                        else if (shallower && !deeper && newDepth > 1)
                        {
                            --newDepth;
                        }

                        if (newDepth > reducedDepth)
                        {
                            // Search with full depth but narrowed score bandwidth (zero-window search)
                            score = -NegaMax(cancellationToken, newDepth, ply + 1, -alpha - 1, -alpha, !cutnode);
                        }

                        // 🔍 Post-LMR continuation history update
                        Debug.Assert((uint)depth < (uint)SearchTablesPinned.DepthCount);
                        var historyBonus = score > alpha
                            ? SearchTablesPinned.HistoryBonus[depth]
                            : -SearchTablesPinned.HistoryMalus[depth];

                        UpdateContinuationHistory(piece, targetSquare, ply, historyBonus);
                    }
                }

                // First searched move is always searched with full depth and full score bandwidth
                // Same if PVS hypothesis is invalidated
                if (visitedMovesCounter == 0 || (score > alpha && score < beta))
                {
#pragma warning disable S2234 // Arguments should be passed in the same order as the method parameters
                    score = -NegaMax(cancellationToken, newDepth, ply + 1, -beta, -alpha, cutnode: false);
#pragma warning restore S2234 // Arguments should be passed in the same order as the method parameters
                }
            }

            // After making a move
            Game.HalfMovesWithoutCaptureOrPawnMove = oldHalfMovesWithoutCaptureOrPawnMove;
            Game.RemoveFromPositionHashHistory();
            position.UnmakeMove(move, gameState);

            if (isRoot)
            {
                var nodesSpentInThisMove = _nodes - previousNodes;
                UpdateMoveNodeCount(move, nodesSpentInThisMove);
            }

            PrintMove(position, ply, move, score);

            if (score > bestScore)
            {
                bestScore = score;

                // Improving alpha
                if (score > alpha)
                {
                    alpha = score;
                    bestMove = move;

                    if (pvNode)
                    {
                        _pVTable.Pointer[pvIndex] = move;
                        CopyPVTableMoves(pvIndex + 1, nextPvIndex, Configuration.EngineSettings.MaxDepth - ply - 1);
                    }

                    nodeType = NodeType.Exact;
                }

                // Beta-cutoff - refutation found, no need to keep searching this line
                if (score >= beta)
                {
                    PrintMessage($"Pruning: {move} is enough");

                    var historyDepth = depth;

                    if (staticEval <= alpha)
                    {
                        ++historyDepth;
                    }

                    // Suggestion by Sirius author
                    if (bestScore >= beta + Configuration.EngineSettings.History_BestScoreBetaMargin)
                    {
                        ++historyDepth;
                    }

                    if (isCapture)
                    {
                        UpdateMoveOrderingHeuristicsOnCaptureBetaCutoff(historyDepth, visitedMoves, visitedMovesCounter, move);
                    }
                    else
                    {
                        UpdateMoveOrderingHeuristicsOnQuietBetaCutoff(position, historyDepth, ply, visitedMoves, visitedMovesCounter, move, isRoot, pvNode, ref evaluationContext);
                    }

                    nodeType = NodeType.Beta;

                    break;
                }
            }

            ++visitedMovesCounter;
        }

        if (!isAnyMoveValid)
        {
            Debug.Assert(bestMove is null);

            bestScore = Position.EvaluateFinalPosition(ply, isInCheck);

            nodeType = NodeType.Exact;
            staticEval = bestScore;
        }

        if (!isVerifyingSE)
        {
            if (!(isInCheck
                || (bestMove is not null
                    && bestMove.Value.CapturedPiece() != (int)Piece.None
                    && SEE.IsGoodCapture(position, bestMove.Value))
                || bestMove?.IsPromotion() == true
                || (nodeType == NodeType.Beta && bestScore <= staticEval)
                || (nodeType == NodeType.Alpha && bestScore >= staticEval)))
            {
                UpdateCorrectionHistory(position, bestScore - staticEval, depth);
            }

            // MultiPV: when not searching the first PV lines, root moves are excluded, so the best move of the initial PV line shouldn't be overwritten
            // searchmoves: the root score and best move always reflect a subset of the moves, so reusing them for future searches makes little sense
            if (!isRoot || (_pvIndex == 0 && _searchMoves.Length == 0))
            {
                _tt.RecordHash(position, Game.HalfMovesWithoutCaptureOrPawnMove, rawStaticEval, depth, ply, bestScore, nodeType, ttPv, bestMove);
            }
        }

        return bestScore;
    }

    /// <summary>
    /// 🔍 ProbCut: tries noisy moves whose SEE can cover the distance between <paramref name="staticEval"/> and <paramref name="probCutBeta"/>,
    /// verifying them with a QSearch first and then with a reduced depth search, both with a zero window around <paramref name="probCutBeta"/>.
    /// Kept out of <see cref="NegaMax"/>, which already exceeds the number of locals the JIT tracks.
    /// </summary>
    /// <returns>The score of the first move that beats <paramref name="probCutBeta"/>, or <see cref="EvaluationConstants.NoScore"/> if none does</returns>
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe int ProbCut(CancellationToken cancellationToken, Position position, int depth, int ply, int probCutBeta, int staticEval, int rawStaticEval,
        bool ttPv, bool cutnode, ShortMove ttBestMove, Bitboard oppositeSideAttacks, Bitboard* oppositeSideAttacksByPiece)
    {
        Move* moves = stackalloc Move[Constants.MaxNumberOfPseudolegalNoisyMovesInAPosition];
        int* moveScores = stackalloc int[Constants.MaxNumberOfPseudolegalNoisyMovesInAPosition];

        var movePicker = new MovePicker(position, ttBestMove, oppositeSideAttacks, oppositeSideAttacksByPiece, ply, moves, moveScores, Constants.MaxNumberOfPseudolegalNoisyMovesInAPosition, isInCheck: false, capturesOnly: true);

        var seeThreshold = probCutBeta - staticEval;
        var probCutDepth = depth - Configuration.EngineSettings.Probcut_DepthReduction;

        ref var stack = ref Game.Stack(ply);

        while (movePicker.TryGetNext(this, position, out var move, out _))
        {
            if (!SEE.HasPositiveScore(position, move, seeThreshold))
            {
                continue;
            }

            _tt.PrefetchTTEntry(position.NextUniqueIdentifier(move), 0);

            var gameState = position.MakeMove(move);

            if (!position.WasProduceByAValidMove())
            {
                position.UnmakeMove(move, gameState);
                continue;
            }

            PrefetchPawnEvalEntry(position);

            ++_nodes;

            PrintPreMove(position, ply, move);

            // Since only noisy moves are generated and they're all irreversible, no repetition check is needed
            var oldHalfMovesWithoutCaptureOrPawnMove = Game.HalfMovesWithoutCaptureOrPawnMove;
            Game.Update50movesRule(move);
            Game.AddToPositionHashHistory(position.UniqueIdentifier);
            stack.Move = move;

            var score = -QuiescenceSearch(cancellationToken, ply + 1, -probCutBeta, -probCutBeta + 1, pvNode: false);

            // QSearch confirms the move holds, verifying it with a reduced depth search
            if (score >= probCutBeta && probCutDepth > 0)
            {
                score = -NegaMax(cancellationToken, probCutDepth, ply + 1, -probCutBeta, -probCutBeta + 1, !cutnode);
            }

            Game.HalfMovesWithoutCaptureOrPawnMove = oldHalfMovesWithoutCaptureOrPawnMove;
            Game.RemoveFromPositionHashHistory();
            position.UnmakeMove(move, gameState);

            PrintMove(position, ply, move, score);

            if (score >= probCutBeta)
            {
                _tt.RecordHash(position, Game.HalfMovesWithoutCaptureOrPawnMove, rawStaticEval, probCutDepth + 1, ply, score, NodeType.Beta, ttPv, move);

                return score;
            }
        }

        return EvaluationConstants.NoScore;
    }

    /// <summary>
    /// Quiescence search implementation, NegaMax alpha-beta style, fail-soft
    /// </summary>
    /// <param name="alpha">
    /// Best score White can achieve, assuming best play by Black.
    /// Defaults to the worse possible score for white, Int.MinValue.
    /// </param>
    /// <param name="beta">
    /// Best score Black can achieve, assuming best play by White
    /// Defaults to the works possible score for Black, Int.MaxValue
    /// </param>
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public unsafe int QuiescenceSearch(CancellationToken cancellationToken, int ply, int alpha, int beta, bool pvNode)
    {
        var position = Game.CurrentPosition;

        cancellationToken.ThrowIfCancellationRequested();

        Span<Bitboard> buffer = stackalloc Bitboard[EvaluationContext.RequiredBufferSize];
        var evaluationContext = new EvaluationContext(buffer);

        if (ply >= Configuration.EngineSettings.MaxDepth)
        {
            if (IsMainEngine)
            {
                _logger.Debug("[#{EngineId}] Max depth {Depth} reached in qsearch - position {FEN}",
                _id, Configuration.EngineSettings.MaxDepth, position.FEN(Game.HalfMovesWithoutCaptureOrPawnMove));
            }
#if MULTITHREAD_DEBUG
            else
            {
                _logger.Trace("[#{EngineId}] Max depth {Depth} reached in qsearch - position {FEN}",
                _id, Configuration.EngineSettings.MaxDepth, position.FEN(Game.HalfMovesWithoutCaptureOrPawnMove));
            }
#endif
            return position.StaticEvaluation(Game.HalfMovesWithoutCaptureOrPawnMove, _pawnEvalTable, ref evaluationContext).Score;
        }

        var pvIndex = PVTable.Indexes[ply];
        var nextPvIndex = PVTable.Indexes[ply + 1];
        _pVTable.Pointer[pvIndex] = _defaultMove;   // Nulling the first value before any returns

        var ttHit = _tt.ProbeHash(position, Game.HalfMovesWithoutCaptureOrPawnMove, ply, out var ttProbeResult);
        var ttScore = ttProbeResult.Score;
        var ttNodeType = ttProbeResult.NodeType;
        var ttPv = pvNode || ttProbeResult.WasPv;

        // QS TT cutoff
        Debug.Assert(ttProbeResult.Depth >= 0, "Assertion failed", "We would need to add it as a TT cutoff condition");

        if (ttHit
            && !pvNode
            && (ttNodeType == NodeType.Exact
                || (ttNodeType == NodeType.Alpha && ttScore <= alpha)
                || (ttNodeType == NodeType.Beta && ttScore >= beta)))
        {
            return ttScore;
        }

        ShortMove ttBestMove = ttProbeResult.BestMove;
        _maxDepthReached.Pointer[ply] = ply;

        var rawStaticEval = ttHit
            ? ttProbeResult.StaticEval
            : position.StaticEvaluation(Game.HalfMovesWithoutCaptureOrPawnMove, _pawnEvalTable, ref evaluationContext).Score;

        Debug.Assert(rawStaticEval != EvaluationConstants.NoScore, "Assertion failed", "All TT entries should have a static eval");

        var staticEval = CorrectStaticEvaluation(position, rawStaticEval);

        ref var stack = ref Game.Stack(ply);
        stack.StaticEval = staticEval;

        int standPat =
            // If we use TT checkmate scores as stand pat, they are propagated as exact scores and mate distances wrongly increase over time
            (Math.Abs(ttScore) < EvaluationConstants.PositiveCheckmateDetectionLimit
                && ((ttNodeType == NodeType.Alpha && ttScore < staticEval)
                    || (ttNodeType == NodeType.Beta && ttScore > staticEval)))
            // || ttNodeType == NodeType.Exact  Not needed due to the cutoff above
            ? ttScore
            : staticEval;

        var isInCheck = position.IsInCheck();

        if (!isInCheck)
        {
            if (!ttHit)
            {
                _tt.SaveStaticEval(position, Game.HalfMovesWithoutCaptureOrPawnMove, rawStaticEval, ttPv);
            }

            // Standing pat beta-cutoff (updating alpha after this check)
            if (standPat >= beta)
            {
                PrintMessage(ply - 1, "Pruning before starting quiescence search");
                return standPat;
            }

            // Better move
            if (standPat > alpha)
            {
                alpha = standPat;
            }
        }

        var oppositeSide = Utils.OppositeSide((int)position.Side);
        var oppositeSideAttacks = evaluationContext.AttacksBySide[oppositeSide];
        if (isInCheck && oppositeSideAttacks == 0)
        {
            // Needed for quiet evasions generation and ordering
            oppositeSideAttacks = position.OppositeSideAttacks(ref evaluationContext);
        }

        // They may not be populated when not in check, but they're only used to order quiet moves
        var oppositeSideAttacksByPiece = evaluationContext.Attacks + Utils.PieceOffset(oppositeSide);

        var poolSize = isInCheck
            ? Constants.MaxNumberOfPseudolegalMovesInAPosition
            : Constants.MaxNumberOfPseudolegalNoisyMovesInAPosition;

        Move* moves = stackalloc Move[poolSize];
        int* moveScores = stackalloc int[poolSize];

        var movePicker = new MovePicker(position, ttBestMove, oppositeSideAttacks, oppositeSideAttacksByPiece, ply, moves, moveScores, poolSize, isInCheck: isInCheck, capturesOnly: !isInCheck);

        var nodeType = NodeType.Alpha;
        Move? bestMove = null;
        int bestScore = isInCheck ? EvaluationConstants.MinEval : standPat;

        bool isAnyMoveValid = false;

        Span<Move> visitedMoves = stackalloc Move[poolSize];
        ref var visitedMovesRef = ref MemoryMarshal.GetReference(visitedMoves);
        int visitedMovesCounter = 0;

        while (movePicker.TryGetNext(this, position, out var move, out var moveScore))
        {
            // 🔍 QSearch move count pruning: when not in check, only the first moves are searched
            // This helps dealing with some search explosions
            if (!isInCheck && visitedMovesCounter >= Configuration.EngineSettings.QS_MaxMovesNotInCheck)
            {
                break;
            }

            // 🔍 QSearch SEE pruning: pruning bad captures (not when in check, where they could be the only way out)
            if (!isInCheck && moveScore < EvaluationConstants.PromotionMoveScoreValue && moveScore >= 0)
            {
                if (!isAnyMoveValid && MoveGenerator.IsValidMove(position, move))
                {
                    isAnyMoveValid = true;
                }

                continue;
            }

            var gameState = position.MakeMove(move);
            if (!position.WasProduceByAValidMove())
            {
                position.UnmakeMove(move, gameState);
                continue;
            }

            isAnyMoveValid = true;

            ++_nodes;
            Unsafe.Add(ref visitedMovesRef, visitedMovesCounter) = move;

            PrintPreMove(position, ply, move, isQuiescence: true);

            // Even if we don't do repetition detection, hmc is part of the TT key, and the hash history is read by the continuation correction history
            var oldHalfMovesWithoutCaptureOrPawnMove = Game.HalfMovesWithoutCaptureOrPawnMove;
            Game.Update50movesRule(move);
            Game.AddToPositionHashHistory(position.UniqueIdentifier);

            // TODO check for threefold or 50 moves repetitions when in check (and therefore, quiet evasions are generated)
            stack.Move = move;

#pragma warning disable S2234 // Arguments should be passed in the same order as the method parameters
            int score = -QuiescenceSearch(cancellationToken, ply + 1, -beta, -alpha, pvNode);
#pragma warning restore S2234 // Arguments should be passed in the same order as the method parameters

            // After making a move
            Game.HalfMovesWithoutCaptureOrPawnMove = oldHalfMovesWithoutCaptureOrPawnMove;
            Game.RemoveFromPositionHashHistory();
            position.UnmakeMove(move, gameState);

            PrintMove(position, ply, move, score, isQuiescence: true);

            if (score > bestScore)
            {
                bestScore = score;

                // Beta-cutoff
                if (score >= beta)
                {
                    PrintMessage($"Pruning: {move} is enough to discard this line");

                    if (move.CapturedPiece() != (int)Piece.None)
                    {
                        UpdateMoveOrderingHeuristicsOnCaptureBetaCutoff(3, visitedMoves, visitedMovesCounter, move);
                    }

                    nodeType = NodeType.Beta;
                    break;
                }

                // Improving alpha
                if (score > alpha)
                {
                    alpha = score;
                    bestMove = move;

                    _pVTable.Pointer[pvIndex] = move;
                    CopyPVTableMoves(pvIndex + 1, nextPvIndex, Configuration.EngineSettings.MaxDepth - ply - 1);

                    nodeType = NodeType.Exact;
                }
            }

            ++visitedMovesCounter;

            // Quiet evasions pruning: once a (non-mated) score is known, only the first plain quiet evasion is searched
            if (isInCheck
                && bestScore > EvaluationConstants.NegativeCheckmateDetectionLimit
                && movePicker.Stage >= Stage.QuietMovesStage)
            {
                break;
            }
        }

        // No valid moves generated
        if (!isAnyMoveValid)
        {
            // If not in check, we assume we have a non-mated position with no captures.
            // Could technically be a stalemate, though, but checking it failed in https://github.com/lynx-chess/Lynx/pull/358 (TODO retry)
            if (!isInCheck)
            {
                // Returning stand pat instead of static eval was neutral in https://github.com/lynx-chess/Lynx/pull/2735
                return staticEval;
            }

            // When in check, if no valid evasion was generated, it's mate
            Debug.Assert(bestMove is null);
            Debug.Assert(!MoveGenerator.CanGenerateAtLeastAValidMove(position, evaluationContext.AttacksBySide[Utils.OppositeSide((int)position.Side)]));

            bestScore = Position.MatedScore(ply);

            nodeType = NodeType.Exact;
            staticEval = bestScore;
        }

        _tt.RecordHash(position, Game.HalfMovesWithoutCaptureOrPawnMove, rawStaticEval, 0, ply, bestScore, nodeType, ttPv, bestMove);

        return bestScore;
    }
}

#pragma warning restore S1192 // CancellationToken parameters must come last
#pragma warning restore CA1068 // CancellationToken parameters must come last
