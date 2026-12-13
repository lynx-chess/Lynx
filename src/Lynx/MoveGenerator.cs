using Lynx.Model;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Lynx;

public static unsafe class MoveGenerator
{
#if DEBUG
    private static readonly NLog.Logger _logger = NLog.LogManager.GetCurrentClassLogger();
#endif

    private const int TRUE = 1;

    internal static int Init() => TRUE;

    /// <summary>
    /// Generates all psuedo-legal moves from <paramref name="position"/>, ordered by <see cref="Move.Score(Position)"/>
    /// </summary>
    /// <param name="capturesOnly">Filters out all moves but captures</param>
    [Obsolete("dev and test only")]
    internal static Move[] GenerateAllMoves(Position position, bool capturesOnly = false)
    {
        Move* moves = stackalloc Move[Constants.MaxNumberOfPseudolegalMovesInAPosition];

        return (capturesOnly
            ? new Span<Move>(moves, GenerateAllCaptures(position, moves, Constants.MaxNumberOfPseudolegalMovesInAPosition))
            : GenerateAllMoves(position, new Span<Move>(moves, Constants.MaxNumberOfPseudolegalMovesInAPosition))).ToArray();
    }

    /// <summary>
    /// Generates all psuedo-legal moves from <paramref name="position"/>, ordered by <see cref="Move.Score(Position)"/>
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Span<Move> GenerateAllMoves(Position position, Span<Move> movePool, Bitboard oppositeSideAttacks = 0)
    {
        Debug.Assert(position.Side != Side.Both);

        int localIndex = 0;

        var offset = Utils.PieceOffset((int)position.Side);

        GenerateAllPawnMoves(ref localIndex, movePool, position, offset);
        GenerateCastlingMoves(ref localIndex, movePool, position, oppositeSideAttacks);
        GenerateKingMoves(ref localIndex, movePool, (int)Piece.K + offset, position, oppositeSideAttacks);
        GenerateAllPieceMoves(ref localIndex, movePool, (int)Piece.N + offset, position);
        GenerateAllPieceMoves(ref localIndex, movePool, (int)Piece.B + offset, position);
        GenerateAllPieceMoves(ref localIndex, movePool, (int)Piece.R + offset, position);
        GenerateAllPieceMoves(ref localIndex, movePool, (int)Piece.Q + offset, position);

        return movePool[..localIndex];
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Move GenerateFullTTMove(ShortMove ttMove, Position position, Bitboard oppositeSideAttacks)
    {
        if (ttMove == 0)
        {
            return 0;
        }

        int intTTMove = ttMove;

        var sourceSquare = intTTMove.SourceSquare();

        var piece = position.Board[sourceSquare];
        if (piece == (int)Piece.None)
        {
            return 0;
        }

        var targetSquare = intTTMove.TargetSquare();
        var capturedPiece = position.Board[targetSquare];

        var pieceSide = Utils.PieceSide(piece);

        // Wrong side, king capture or same side king capture (taking into account DFRC castling)
        if (pieceSide != position.Side
            || capturedPiece == (int)Piece.K
            || capturedPiece == (int)Piece.k
            || (capturedPiece != (int)Piece.None
                && pieceSide == Utils.PieceSide(capturedPiece)
                && (!Configuration.EngineSettings.IsChess960
                    || (ttMove != (ShortMove)position.WhiteShortCastle
                        && ttMove != (ShortMove)position.WhiteLongCastle
                        && ttMove != (ShortMove)position.BlackShortCastle
                        && ttMove != (ShortMove)position.BlackLongCastle))))
        {
            return 0;
        }

        switch (piece)
        {
            case (int)Piece.N:
            case (int)Piece.n:
                {
                    return MoveExtensions.Encode(sourceSquare, targetSquare, piece, capturedPiece);
                }
            case (int)Piece.B:
            case (int)Piece.R:
            case (int)Piece.Q:
            case (int)Piece.b:
            case (int)Piece.r:
            case (int)Piece.q:
                {
                    var occupancy = position.OccupancyBitboards[(int)Side.Both];

                    if ((occupancy & Attacks.RaysBetween(sourceSquare, targetSquare)).NotEmpty())
                    {
                        // This would imply jumping over a piece
                        return 0;
                    }

                    return MoveExtensions.Encode(sourceSquare, targetSquare, piece, capturedPiece);
                }
            case (int)Piece.K:
                {
                    var occupancy = position.OccupancyBitboards[(int)Side.Both];

                    if (ttMove == (ShortMove)position.WhiteShortCastle)
                    {
                        return (position.Castle & (int)CastlingRights.WK) != 0
                                && (occupancy & position.KingsideCastlingFreeSquares[(int)Side.White]).Empty()
                                && !position.AreSquaresAttacked(position.KingsideCastlingNonAttackedSquares[(int)Side.White], Side.Black, oppositeSideAttacks)
                            ? position.WhiteShortCastle
                            : 0;
                    }

                    if (ttMove == (ShortMove)position.WhiteLongCastle)
                    {
                        return (position.Castle & (int)CastlingRights.WQ) != 0
                                && (occupancy & position.QueensideCastlingFreeSquares[(int)Side.White]).Empty()
                                && !position.AreSquaresAttacked(position.QueensideCastlingNonAttackedSquares[(int)Side.White], Side.Black, oppositeSideAttacks)
                            ? position.WhiteLongCastle
                            : 0;
                    }

                    return MoveExtensions.Encode(sourceSquare, targetSquare, piece, capturedPiece);
                }
            case (int)Piece.k:
                {
                    var occupancy = position.OccupancyBitboards[(int)Side.Both];

                    if (ttMove == (ShortMove)position.BlackShortCastle)
                    {
                        return (position.Castle & (int)CastlingRights.BK) != 0
                                && (occupancy & position.KingsideCastlingFreeSquares[(int)Side.Black]).Empty()
                                && !position.AreSquaresAttacked(position.KingsideCastlingNonAttackedSquares[(int)Side.Black], Side.White, oppositeSideAttacks)
                            ? position.BlackShortCastle
                            : 0;
                    }

                    if (ttMove == (ShortMove)position.BlackLongCastle)
                    {
                        return (position.Castle & (int)CastlingRights.BQ) != 0
                                && (occupancy & position.QueensideCastlingFreeSquares[(int)Side.Black]).Empty()
                                && !position.AreSquaresAttacked(position.QueensideCastlingNonAttackedSquares[(int)Side.Black], Side.White, oppositeSideAttacks)
                            ? position.BlackLongCastle
                            : 0;
                    }

                    return MoveExtensions.Encode(sourceSquare, targetSquare, piece, capturedPiece);
                }
            case (int)Piece.P:
            case (int)Piece.p:
                {
                    var promotedPiece = intTTMove.PromotedPiece();

                    var pawnPush = Utils.PawhPushSquare((int)position.Side);
                    var singlePushSquare = sourceSquare + pawnPush;

                    // Single pawn push
                    if (targetSquare == singlePushSquare)
                    {
                        return MoveExtensions.EncodePromotion(sourceSquare, targetSquare, piece, promotedPiece);
                    }

                    // Double pawn push
                    var doublePushSquare = singlePushSquare + pawnPush;
                    if (targetSquare == doublePushSquare)
                    {
                        return MoveExtensions.EncodeDoublePawnPush(sourceSquare, doublePushSquare, piece);
                    }

                    // En passant
                    if (targetSquare == (int)position.EnPassant)
                    {
                        var pieceOffset = Utils.PieceOffset((int)position.Side);
                        return MoveExtensions.EncodeEnPassant(sourceSquare, targetSquare, piece, (int)Piece.p - pieceOffset);
                    }

                    var move = MoveExtensions.EncodeCapture(sourceSquare, targetSquare, piece, capturedPiece);

                    return promotedPiece == (int)Piece.None
                        ? move
                        : MoveExtensions.EncodePromotionFromPawnMove(move, promotedPiece);
                }
            case (int)Piece.None:
            case (int)Piece.Unknown:
                {
                    return 0;
                }
        }

        return 0;
    }

    /// <summary>
    /// Generates all pseudo-legal quiet moves from <paramref name="position"/>, castling included.
    /// Complements <see cref="GenerateAllCaptures(Position, Move*, int, Bitboard)"/>.
    /// </summary>
    /// <returns>Number of moves written to <paramref name="moves"/></returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int GenerateAllQuiets(Position position, Move* buffer, int bufferLength, Bitboard oppositeSideAttacks)
    {
        Debug.Assert(position.Side != Side.Both);

        var movePool = MemoryMarshal.CreateSpan(ref *buffer, bufferLength);
        int localIndex = 0;

        var offset = Utils.PieceOffset((int)position.Side);

        GeneratePawnQuiets(ref localIndex, movePool, position, offset);
        GenerateCastlingMoves(ref localIndex, movePool, position, oppositeSideAttacks);
        GenerateQuietKingMoves(ref localIndex, movePool, (int)Piece.K + offset, position, oppositeSideAttacks);
        GenerateQuietPieceMoves(ref localIndex, movePool, (int)Piece.N + offset, position);
        GenerateQuietPieceMoves(ref localIndex, movePool, (int)Piece.B + offset, position);
        GenerateQuietPieceMoves(ref localIndex, movePool, (int)Piece.R + offset, position);
        GenerateQuietPieceMoves(ref localIndex, movePool, (int)Piece.Q + offset, position);

        return localIndex;
    }

    /// <summary>
    /// Generates all psuedo-legal captures from <paramref name="position"/>, ordered by <see cref="Move.Score(Position)"/>.
    /// Complements <see cref="GenerateAllQuiets(Position, Move*, int, ulong)"/>.
    /// </summary>
    /// <returns>Number of moves written to <paramref name="moves"/></returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int GenerateAllCaptures(Position position, Move* buffer, int bufferLength, Bitboard oppositeSideAttacks = 0)
    {
        Debug.Assert(position.Side != Side.Both);

        var movePool = MemoryMarshal.CreateSpan(ref *buffer, bufferLength);
        int localIndex = 0;

        var offset = Utils.PieceOffset((int)position.Side);

        GeneratePawnCapturesAndPromotions(ref localIndex, movePool, position, offset);
        GenerateKingCaptures(ref localIndex, movePool, (int)Piece.K + offset, position, oppositeSideAttacks);
        GeneratePieceCaptures(ref localIndex, movePool, (int)Piece.N + offset, position);
        GeneratePieceCaptures(ref localIndex, movePool, (int)Piece.B + offset, position);
        GeneratePieceCaptures(ref localIndex, movePool, (int)Piece.R + offset, position);
        GeneratePieceCaptures(ref localIndex, movePool, (int)Piece.Q + offset, position);

        return localIndex;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GenerateAllPawnMoves(ref int localIndex, Span<Move> movePool, Position position, int offset)
    {
        var occupancy = position.OccupancyBitboards[(int)Side.Both];
        var piece = (int)Piece.P + offset;
        var pawnPush = Utils.PawhPushSquare((int)position.Side);
        int oppositeSide = Utils.OppositeSide((int)position.Side);
        var bitboard = position.PieceBitboards[piece];

        var pawnAttacks = Attacks.PawnAttacks((int)position.Side);

        ref Move movePoolRef = ref MemoryMarshal.GetReference(movePool);

        while (bitboard.NotEmpty())
        {
            bitboard = bitboard.WithoutLS1B(out int sourceSquare);

            var sourceRank = sourceSquare >> 3;

            Debug.Assert(sourceRank != 0 && sourceRank != 7, $"There's a non-promoted {position.Side} pawn in rank {sourceRank})");

            // Pawn pushes
            var singlePushSquare = sourceSquare + pawnPush;
            if (!occupancy.GetBit(singlePushSquare))
            {
                // Single pawn push
                var singlePawnPush = MoveExtensions.Encode(sourceSquare, singlePushSquare, piece);

                var targetRank = singlePushSquare >> 3;
                if (targetRank == 0 || targetRank == 7)
                {
                    // Promotion
                    var knightPromo = MoveExtensions.EncodePromotionFromPawnMove(singlePawnPush, promotedPiece: (int)Piece.N + offset);

                    Unsafe.Add(ref movePoolRef, localIndex) = knightPromo + 3;         // Q
                    Unsafe.Add(ref movePoolRef, localIndex + 1) = knightPromo + 2;     // R
                    Unsafe.Add(ref movePoolRef, localIndex + 2) = knightPromo;         // N
                    Unsafe.Add(ref movePoolRef, localIndex + 3) = knightPromo + 1;     // B

                    localIndex += 4;
                }
                else
                {
                    Unsafe.Add(ref movePoolRef, localIndex++) = singlePawnPush;

                    // Double pawn push
                    // Inside of the single pawn push if because singlePush square cannot be occupied either
                    if ((sourceRank == 1)        // position.Side == Side.Black is always true, otherwise targetRank would be 0
                        || (sourceRank == 6))    // position.Side == Side.White is always true, otherwise targetRank would be 7
                    {
                        var doublePushSquare = singlePushSquare + pawnPush;

                        if (!occupancy.GetBit(doublePushSquare))
                        {
                            Unsafe.Add(ref movePoolRef, localIndex++) = MoveExtensions.EncodeDoublePawnPush(sourceSquare, doublePushSquare, piece);
                        }
                    }
                }
            }

            var attacks = pawnAttacks[sourceSquare];

            // En passant
            if (position.EnPassant != BoardSquare.noSquare && attacks.GetBit((int)position.EnPassant))
            // We assume that position.OccupancyBitboards[oppositeOccupancy].GetBit(targetSquare + singlePush) == true
            {
                Unsafe.Add(ref movePoolRef, localIndex++) = MoveExtensions.EncodeEnPassant(sourceSquare, (int)position.EnPassant, piece, capturedPiece: (int)Piece.p - offset);
            }

            // Captures
            var attackedSquares = attacks & position.OccupancyBitboards[oppositeSide];
            while (attackedSquares.NotEmpty())
            {
                attackedSquares = attackedSquares.WithoutLS1B(out int targetSquare);
                var capturedPiece = position.Board[targetSquare];

                var pawnCapture = MoveExtensions.EncodeCapture(sourceSquare, targetSquare, piece, capturedPiece);

                var targetRank = targetSquare >> 3;
                if (targetRank == 0 || targetRank == 7)
                {
                    // Capture with promotion
                    var knightPromo = MoveExtensions.EncodePromotionFromPawnMove(pawnCapture, promotedPiece: (int)Piece.N + offset);

                    Unsafe.Add(ref movePoolRef, localIndex) = knightPromo + 3;
                    Unsafe.Add(ref movePoolRef, localIndex + 1) = knightPromo + 2;
                    Unsafe.Add(ref movePoolRef, localIndex + 2) = knightPromo;
                    Unsafe.Add(ref movePoolRef, localIndex + 3) = knightPromo + 1;

                    localIndex += 4;
                }
                else
                {
                    Unsafe.Add(ref movePoolRef, localIndex++) = pawnCapture;
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GeneratePawnQuiets(ref int localIndex, Span<Move> movePool, Position position, int offset)
    {
        var occupancy = position.OccupancyBitboards[(int)Side.Both];
        var piece = (int)Piece.P + offset;
        var pawnPush = Utils.PawhPushSquare((int)position.Side);
        var bitboard = position.PieceBitboards[piece];

        ref Move movePoolRef = ref MemoryMarshal.GetReference(movePool);

        while (bitboard.NotEmpty())
        {
            bitboard = bitboard.WithoutLS1B(out int sourceSquare);

            var sourceRank = sourceSquare >> 3;
            Debug.Assert(sourceRank != 0 && sourceRank != 7, $"There's a non-promoted {position.Side} pawn in rank {sourceRank})");

            // Pawn pushes
            var singlePushSquare = sourceSquare + pawnPush;
            if (!occupancy.GetBit(singlePushSquare))
            {
                // Single pawn push
                var targetRank = singlePushSquare >> 3;

                if (targetRank != 0 && targetRank != 7)
                {
                    Unsafe.Add(ref movePoolRef, localIndex++) = MoveExtensions.Encode(sourceSquare, singlePushSquare, piece);

                    // Double pawn push
                    // Inside of the single pawn push if because singlePush square cannot be occupied either
                    if ((sourceRank == 1)        // position.Side == Side.Black is always true, otherwise targetRank would be 0
                        || (sourceRank == 6))    // position.Side == Side.White is always true, otherwise targetRank would be 7
                    {
                        var doublePushSquare = singlePushSquare + pawnPush;

                        if (!occupancy.GetBit(doublePushSquare))
                        {
                            Unsafe.Add(ref movePoolRef, localIndex++) = MoveExtensions.EncodeDoublePawnPush(sourceSquare, doublePushSquare, piece);
                        }
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GeneratePawnCapturesAndPromotions(ref int localIndex, Span<Move> movePool, Position position, int offset)
    {
        var piece = (int)Piece.P + offset;
        var pawnPush = Utils.PawhPushSquare((int)position.Side);
        int oppositeSide = Utils.OppositeSide((int)position.Side);
        var bitboard = position.PieceBitboards[piece];

        var occupancy = position.OccupancyBitboards[(int)Side.Both];
        var oppositeSidePieces = position.OccupancyBitboards[oppositeSide];

        var pawnAttacks = Attacks.PawnAttacks((int)position.Side);

        ref Move movePoolRef = ref MemoryMarshal.GetReference(movePool);

        while (bitboard.NotEmpty())
        {
            bitboard = bitboard.WithoutLS1B(out int sourceSquare);

            var sourceRank = sourceSquare >> 3;

            Debug.Assert(sourceRank != 0 && sourceRank != 7, $"There's a non-promoted {position.Side} pawn in rank {sourceRank})");

            // Pawn pushes
            var singlePushSquare = sourceSquare + pawnPush;
            if (!occupancy.GetBit(singlePushSquare))
            {
                // Single pawn push
                var singlePawnPush = MoveExtensions.Encode(sourceSquare, singlePushSquare, piece);

                var targetRank = singlePushSquare >> 3;
                if (targetRank == 0 || targetRank == 7)
                {
                    // Promotion
                    var knightPromo = MoveExtensions.EncodePromotionFromPawnMove(singlePawnPush, promotedPiece: (int)Piece.N + offset);

                    Unsafe.Add(ref movePoolRef, localIndex) = knightPromo + 3;         // Q
                    Unsafe.Add(ref movePoolRef, localIndex + 1) = knightPromo + 2;     // R
                    Unsafe.Add(ref movePoolRef, localIndex + 2) = knightPromo;         // N
                    Unsafe.Add(ref movePoolRef, localIndex + 3) = knightPromo + 1;     // B

                    localIndex += 4;
                }
            }

            var attacks = pawnAttacks[sourceSquare];

            // En passant
            if (position.EnPassant != BoardSquare.noSquare && attacks.GetBit((int)position.EnPassant))
            // We assume that position.OccupancyBitboards[oppositeOccupancy].GetBit(targetSquare + singlePush) == true
            {
                Unsafe.Add(ref movePoolRef, localIndex++) = MoveExtensions.EncodeEnPassant(sourceSquare, (int)position.EnPassant, piece, capturedPiece: (int)Piece.p - offset);
            }

            // Captures
            var attackedSquares = attacks & oppositeSidePieces;
            while (attackedSquares.NotEmpty())
            {
                attackedSquares = attackedSquares.WithoutLS1B(out int targetSquare);
                var capturedPiece = position.Board[targetSquare];

                var pawnCapture = MoveExtensions.EncodeCapture(sourceSquare, targetSquare, piece, capturedPiece);

                var targetRank = targetSquare >> 3;
                if (targetRank == 0 || targetRank == 7)
                {
                    // Capture with promotion
                    var knightPromo = MoveExtensions.EncodePromotionFromPawnMove(pawnCapture, promotedPiece: (int)Piece.N + offset);

                    Unsafe.Add(ref movePoolRef, localIndex) = knightPromo + 3;         // Q
                    Unsafe.Add(ref movePoolRef, localIndex + 1) = knightPromo + 2;     // R
                    Unsafe.Add(ref movePoolRef, localIndex + 2) = knightPromo;         // N
                    Unsafe.Add(ref movePoolRef, localIndex + 3) = knightPromo + 1;     // B

                    localIndex += 4;
                }
                else
                {
                    Unsafe.Add(ref movePoolRef, localIndex++) = pawnCapture;
                }
            }
        }
    }

    /// <summary>
    /// Obvious moves that put the king in check have been discarded, but the rest still need to be discarded
    /// see FEN position "8/8/8/2bbb3/2bKb3/2bbb3/8/8 w - - 0 1", where 4 legal moves (corners) are found
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void GenerateCastlingMoves(ref int localIndex, Span<int> movePool, Position position, Bitboard oppositeSideAttacks)
    {
        var castlingRights = position.Castle;

        if (castlingRights != default)
        {
            var occupancy = position.OccupancyBitboards[(int)Side.Both];

            if (position.Side == Side.White)
            {
                if ((castlingRights & (int)CastlingRights.WK) != default
                    && (occupancy & position.KingsideCastlingFreeSquares[(int)Side.White]).Empty()
                    && !position.AreSquaresAttacked(position.KingsideCastlingNonAttackedSquares[(int)Side.White], Side.Black, oppositeSideAttacks))
                {
                    movePool[localIndex++] = position.WhiteShortCastle;
                }

                if ((castlingRights & (int)CastlingRights.WQ) != default
                    && (occupancy & position.QueensideCastlingFreeSquares[(int)Side.White]).Empty()
                    && !position.AreSquaresAttacked(position.QueensideCastlingNonAttackedSquares[(int)Side.White], Side.Black, oppositeSideAttacks))

                {
                    movePool[localIndex++] = position.WhiteLongCastle;
                }
            }
            else
            {
                if ((castlingRights & (int)CastlingRights.BK) != default
                    && (occupancy & position.KingsideCastlingFreeSquares[(int)Side.Black]).Empty()
                    && !position.AreSquaresAttacked(position.KingsideCastlingNonAttackedSquares[(int)Side.Black], Side.White, oppositeSideAttacks))
                {
                    movePool[localIndex++] = position.BlackShortCastle;
                }

                if ((castlingRights & (int)CastlingRights.BQ) != default
                    && (occupancy & position.QueensideCastlingFreeSquares[(int)Side.Black]).Empty()
                    && !position.AreSquaresAttacked(position.QueensideCastlingNonAttackedSquares[(int)Side.Black], Side.White, oppositeSideAttacks))
                {
                    movePool[localIndex++] = position.BlackLongCastle;
                }
            }
        }
    }

    /// <summary>
    /// Generate Knight, Bishop, Rook and Queen moves
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GenerateAllPieceMoves(ref int localIndex, Span<Move> movePool, int piece, Position position)
    {
        var bitboard = position.PieceBitboards[piece];

        var occupancy = position.OccupancyBitboards[(int)Side.Both];
        var squaresNotOccupiedByUs = ~position.OccupancyBitboards[(int)position.Side];

        ref Move movePoolRef = ref MemoryMarshal.GetReference(movePool);

        while (bitboard.NotEmpty())
        {
            bitboard = bitboard.WithoutLS1B(out int sourceSquare);

            var attacks = PieceAttacks(piece, sourceSquare, occupancy)
                & squaresNotOccupiedByUs;

            while (attacks.NotEmpty())
            {
                attacks = attacks.WithoutLS1B(out int targetSquare);

                Debug.Assert(occupancy.GetBit(targetSquare) == (position.Board[targetSquare] != (int)Piece.None));

                Unsafe.Add(ref movePoolRef, localIndex++) = MoveExtensions.Encode(sourceSquare, targetSquare, piece, capturedPiece: position.Board[targetSquare]);
            }
        }
    }

    /// <summary>
    /// Generate Knight, Bishop, Rook and Queen quiet moves.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GenerateQuietPieceMoves(ref int localIndex, Span<Move> movePool, int piece, Position position)
    {
        var bitboard = position.PieceBitboards[piece];

        var occupancy = position.OccupancyBitboards[(int)Side.Both];
        var emptySquares = ~occupancy;

        ref Move movePoolRef = ref MemoryMarshal.GetReference(movePool);

        while (bitboard.NotEmpty())
        {
            bitboard = bitboard.WithoutLS1B(out int sourceSquare);

            var attacks = PieceAttacks(piece, sourceSquare, occupancy)
                & emptySquares;

            while (attacks.NotEmpty())
            {
                attacks = attacks.WithoutLS1B(out int targetSquare);
                Unsafe.Add(ref movePoolRef, localIndex++) = MoveExtensions.Encode(sourceSquare, targetSquare, piece);
            }
        }
    }

    /// <summary>
    /// Generate Knight, Bishop, Rook and Queen capture moves.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GeneratePieceCaptures(ref int localIndex, Span<Move> movePool, int piece, Position position)
    {
        var bitboard = position.PieceBitboards[piece];
        var oppositeSide = Utils.OppositeSide((int)position.Side);

        var occupancy = position.OccupancyBitboards[(int)Side.Both];
        var oppositeSidePieces = position.OccupancyBitboards[oppositeSide];

        ref Move movePoolRef = ref MemoryMarshal.GetReference(movePool);

        while (bitboard.NotEmpty())
        {
            bitboard = bitboard.WithoutLS1B(out int sourceSquare);

            var attacks = PieceAttacks(piece, sourceSquare, occupancy)
                & oppositeSidePieces;

            while (attacks.NotEmpty())
            {
                attacks = attacks.WithoutLS1B(out int targetSquare);
                Unsafe.Add(ref movePoolRef, localIndex++) = MoveExtensions.EncodeCapture(sourceSquare, targetSquare, piece, position.Board[targetSquare]);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GenerateKingMoves(ref int localIndex, Span<Move> movePool, int piece, Position position, Bitboard oppositeSideAttacks)
    {
        var sourceSquare = position.PieceBitboards[piece].GetLS1BIndex();
        var occupancy = position.OccupancyBitboards[(int)Side.Both];

        Debug.Assert((uint)sourceSquare < Position.BoardLength);

        var attacks = Attacks.KingAttacks[sourceSquare]
            & ~position.OccupancyBitboards[(int)position.Side]
            & ~oppositeSideAttacks;

        ref Move movePoolRef = ref MemoryMarshal.GetReference(movePool);

        while (attacks.NotEmpty())
        {
            attacks = attacks.WithoutLS1B(out var targetSquare);

            Debug.Assert(occupancy.GetBit(targetSquare) == (position.Board[targetSquare] != (int)Piece.None));

            Unsafe.Add(ref movePoolRef, localIndex++) = MoveExtensions.Encode(sourceSquare, targetSquare, piece, capturedPiece: position.Board[targetSquare]);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GenerateQuietKingMoves(ref int localIndex, Span<Move> movePool, int piece, Position position, Bitboard oppositeSideKingAttacks)
    {
        var sourceSquare = position.PieceBitboards[piece].GetLS1BIndex();
        var occupancy = position.OccupancyBitboards[(int)Side.Both];

        Debug.Assert((uint)sourceSquare < Position.BoardLength);

        var attacks = Attacks.KingAttacks[sourceSquare]
            & ~occupancy
            & ~oppositeSideKingAttacks;

        ref Move movePoolRef = ref MemoryMarshal.GetReference(movePool);

        while (attacks.NotEmpty())
        {
            attacks = attacks.WithoutLS1B(out var targetSquare);
            Unsafe.Add(ref movePoolRef, localIndex++) = MoveExtensions.Encode(sourceSquare, targetSquare, piece);
        }
    }

    /// <summary>
    /// Generate King capture moves
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GenerateKingCaptures(ref int localIndex, Span<Move> movePool, int piece, Position position, Bitboard oppositeSideAttacks)
    {
        var sourceSquare = position.PieceBitboards[piece].GetLS1BIndex();
        var oppositeSide = Utils.OppositeSide((int)position.Side);

        Debug.Assert((uint)sourceSquare < Position.BoardLength);

        var attacks = Attacks.KingAttacks[sourceSquare]
            & position.OccupancyBitboards[oppositeSide]
            & ~oppositeSideAttacks;
        ref Move movePoolRef = ref MemoryMarshal.GetReference(movePool);

        while (attacks.NotEmpty())
        {
            attacks = attacks.WithoutLS1B(out var targetSquare);

            var capturedPiece = position.Board[targetSquare];
            Unsafe.Add(ref movePoolRef, localIndex++) = MoveExtensions.EncodeCapture(sourceSquare, targetSquare, piece, capturedPiece);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool CanGenerateAtLeastAValidMove(Position position, Bitboard oppositeSideAttacks = 0)
    {
        Debug.Assert(position.Side != Side.Both);

        var offset = Utils.PieceOffset((int)position.Side);
        var kingSquare = position.PieceBitboards[(int)Piece.K + offset].GetLS1BIndex();

#if DEBUG
        try
        {
#endif
            return IsAnyPawnMoveValid(position, offset, kingSquare)
                || IsAnyKingMoveValid((int)Piece.K + offset, position, oppositeSideAttacks)
                || IsAnyPieceMoveValid((int)Piece.Q + offset, position, kingSquare)
                || IsAnyPieceMoveValid((int)Piece.B + offset, position, kingSquare)
                || IsAnyPieceMoveValid((int)Piece.N + offset, position, kingSquare)
                || IsAnyPieceMoveValid((int)Piece.R + offset, position, kingSquare)
                || IsAnyCastlingMoveValid(position, oppositeSideAttacks);
#if DEBUG
        }
        catch (Exception e)
        {
            _logger.Error(e, $"Error in {nameof(CanGenerateAtLeastAValidMove)}");
            return false;
        }
#endif
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsAnyPawnMoveValid(Position position, int offset, int kingSquare)
    {
        var piece = (int)Piece.P + offset;
        var pawnPush = Utils.PawhPushSquare((int)position.Side);
        int oppositeSide = Utils.OppositeSide((int)position.Side);
        var bitboard = position.PieceBitboards[piece];

        var occupancy = position.OccupancyBitboards[(int)Side.Both];
        var oppositeSidePieces = position.OccupancyBitboards[oppositeSide];

        while (bitboard.NotEmpty())
        {
            bitboard = bitboard.WithoutLS1B(out int sourceSquare);

            var sourceRank = sourceSquare >> 3;

            Debug.Assert(sourceRank != 0 && sourceRank != 7, $"There's a non-promoted {position.Side} pawn in rank {sourceRank})");

            // Pawn pushes
            var singlePushSquare = sourceSquare + pawnPush;
            if (!occupancy.GetBit(singlePushSquare))
            {
                // Single pawn push, including promotions
                if (MoveLeavesKingSafe(position, sourceSquare, singlePushSquare, kingSquare))
                {
                    return true;
                }

                var targetRank = singlePushSquare >> 3;
                if (targetRank != 0 && targetRank != 7)  // Not a promotion
                {
                    // Double pawn push
                    // Inside of the if because singlePush square cannot be occupied either
                    var doublePushSquare = singlePushSquare + pawnPush;
                    if (!occupancy.GetBit(doublePushSquare)
                        && (sourceRank == 1         // position.Side == Side.Black is always true, otherwise targetRank would be 0
                            || sourceRank == 6)     // position.Side == Side.White is always true, otherwise targetRank would be 7
                        && MoveLeavesKingSafe(position, sourceSquare, doublePushSquare, kingSquare))
                    {
                        return true;
                    }
                }
            }

            var attacks = Attacks.PawnAttacks((int)position.Side, sourceSquare);

            // En passant
            if (position.EnPassant != BoardSquare.noSquare && attacks.GetBit((int)position.EnPassant)
                // We assume that position.OccupancyBitboards[oppositeOccupancy].GetBit(targetSquare + singlePush) == true
                && IsValidMove(position, MoveExtensions.EncodeEnPassant(sourceSquare, (int)position.EnPassant, piece))) // Could add here capturedPiece: (int)Piece.p - offset
            {
                return true;
            }

            // Captures, including promotions with captures
            var attackedSquares = attacks & oppositeSidePieces;
            while (attackedSquares.NotEmpty())
            {
                attackedSquares = attackedSquares.WithoutLS1B(out int targetSquare);

                if (MoveLeavesKingSafe(position, sourceSquare, targetSquare, kingSquare))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Obvious moves that put the king in check have been discarded, but the rest still need to be discarded
    /// see FEN position "8/8/8/2bbb3/2bKb3/2bbb3/8/8 w - - 0 1", where 4 legal moves (corners) are found
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsAnyCastlingMoveValid(Position position, Bitboard oppositeSideAttacks)
    {
        // TODO: move to position?

        var castlingRights = position.Castle;

        if (castlingRights != default)
        {
            var occupancy = position.OccupancyBitboards[(int)Side.Both];

            if (position.Side == Side.White)
            {
                if ((castlingRights & (int)CastlingRights.WK) != default
                    && (occupancy & position.KingsideCastlingFreeSquares[(int)Side.White]).Empty()
                    && !position.AreSquaresAttacked(position.KingsideCastlingNonAttackedSquares[(int)Side.White], Side.Black, oppositeSideAttacks)
                    && IsValidMove(position, position.WhiteShortCastle))
                {
                    return true;
                }

                if ((castlingRights & (int)CastlingRights.WQ) != default
                    && (occupancy & position.QueensideCastlingFreeSquares[(int)Side.White]).Empty()
                    && !position.AreSquaresAttacked(position.QueensideCastlingNonAttackedSquares[(int)Side.White], Side.Black, oppositeSideAttacks)
                    && IsValidMove(position, position.WhiteLongCastle))
                {
                    return true;
                }
            }
            else
            {
                if ((castlingRights & (int)CastlingRights.BK) != default
                    && (occupancy & position.KingsideCastlingFreeSquares[(int)Side.Black]).Empty()
                    && !position.AreSquaresAttacked(position.KingsideCastlingNonAttackedSquares[(int)Side.Black], Side.White, oppositeSideAttacks)
                    && IsValidMove(position, position.BlackShortCastle))
                {
                    return true;
                }

                if ((castlingRights & (int)CastlingRights.BQ) != default
                    && (occupancy & position.QueensideCastlingFreeSquares[(int)Side.Black]).Empty()
                    && !position.AreSquaresAttacked(position.QueensideCastlingNonAttackedSquares[(int)Side.Black], Side.White, oppositeSideAttacks)
                    && IsValidMove(position, position.BlackLongCastle))
                {
                    return true;
                }
            }
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsAnyPieceMoveValid(int piece, Position position, int kingSquare)
    {
        Debug.Assert(piece != (int)Piece.K);
        Debug.Assert(piece != (int)Piece.k);
        Debug.Assert(piece != (int)Piece.P);
        Debug.Assert(piece != (int)Piece.p);

        var bitboard = position.PieceBitboards[piece];

        var occupancy = position.OccupancyBitboards[(int)Side.Both];
        var squaresNotOccupiedByUs = ~position.OccupancyBitboards[(int)position.Side];

        while (bitboard.NotEmpty())
        {
            bitboard = bitboard.WithoutLS1B(out int sourceSquare);

            var attacks = PieceAttacks(piece, sourceSquare, occupancy)
                & squaresNotOccupiedByUs;

            while (attacks.NotEmpty())
            {
                attacks = attacks.WithoutLS1B(out int targetSquare);

                Debug.Assert(occupancy.GetBit(targetSquare) == (position.Board[targetSquare] != (int)Piece.None));

                if (MoveLeavesKingSafe(position, sourceSquare, targetSquare, kingSquare))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Castling moves not included
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsAnyKingMoveValid(int piece, Position position, Bitboard oppositeSideAttacks)
    {
        var sourceSquare = position.PieceBitboards[piece].GetLS1BIndex();
        var occupancy = position.OccupancyBitboards[(int)Side.Both];

        Debug.Assert((uint)sourceSquare < Position.BoardLength);

        var attacks = Attacks.KingAttacks[sourceSquare]
            & ~position.OccupancyBitboards[(int)position.Side]
            & ~oppositeSideAttacks;

        while (attacks.NotEmpty())
        {
            attacks = attacks.WithoutLS1B(out var targetSquare);

            Debug.Assert(occupancy.GetBit(targetSquare) == (position.Board[targetSquare] != (int)Piece.None));

            if (MoveLeavesKingSafe(position, sourceSquare, targetSquare, kingSquareAfterMove: targetSquare))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Checks whether the side to move's king, on <paramref name="kingSquareAfterMove"/>, would be attacked after a move from <paramref name="sourceSquare"/> to <paramref name="targetSquare"/>
    /// Lightweight version of <see cref="IsValidMove(Position, Move)"/> for non-castling, non-en-passant moves: this one's faster because it avoids making and unmaking the move.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool MoveLeavesKingSafe(Position position, int sourceSquare, int targetSquare, int kingSquareAfterMove)
    {
        Debug.Assert((uint)sourceSquare < Position.BoardLength);
        Debug.Assert((uint)targetSquare < Position.BoardLength);
        Debug.Assert((uint)kingSquareAfterMove < Position.BoardLength);

        var side = (int)position.Side;
        var oppositeSideOffset = Utils.PieceOffset(Utils.OppositeSide(side));
        var pieceBitboards = position.PieceBitboards;

        var occupancyAfterMove = position.OccupancyBitboards[(int)Side.Both];
        occupancyAfterMove.PopBit(sourceSquare);
        occupancyAfterMove.SetBit(targetSquare);

        var queens = pieceBitboards[(int)Piece.Q + oppositeSideOffset];

        var attackers =
            (Attacks.RookAttacks(kingSquareAfterMove, occupancyAfterMove) & (pieceBitboards[(int)Piece.R + oppositeSideOffset] | queens))
            | (Attacks.BishopAttacks(kingSquareAfterMove, occupancyAfterMove) & (pieceBitboards[(int)Piece.B + oppositeSideOffset] | queens))
            | (Attacks.KnightAttacks[kingSquareAfterMove] & pieceBitboards[(int)Piece.N + oppositeSideOffset])
            | (Attacks.PawnAttacks(side, kingSquareAfterMove) & pieceBitboards[(int)Piece.P + oppositeSideOffset])
            | (Attacks.KingAttacks[kingSquareAfterMove] & pieceBitboards[(int)Piece.K + oppositeSideOffset]);

        // A captured piece doesn't attack anymore
        return attackers.PopBit(targetSquare).Empty();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Bitboard PieceAttacks(int piece, int square, Bitboard occupancy)
    {
        Debug.Assert(piece != (int)Piece.None && piece != (int)Piece.Unknown);
        Debug.Assert((uint)square < Position.BoardLength);

        return piece switch
        {
            (int)Piece.P => Attacks.PawnAttacks((int)Side.White, square),
            (int)Piece.p => Attacks.PawnAttacks((int)Side.Black, square),
            (int)Piece.N or (int)Piece.n => Attacks.KnightAttacks[square],
            (int)Piece.B or (int)Piece.b => Attacks.BishopAttacks(square, occupancy),
            (int)Piece.R or (int)Piece.r => Attacks.RookAttacks(square, occupancy),
            (int)Piece.Q or (int)Piece.q => Attacks.QueenAttacks(square, occupancy),
            _ => Attacks.KingAttacks[square],
        };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static bool IsValidMove(Position position, Move move)
    {
        var gameState = position.MakeMove(move);

        bool result = position.WasProduceByAValidMove();
        position.UnmakeMove(move, gameState);

        return result;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool IsPseudoLegal(Position position, Move move, Bitboard oppositeSideAttacks)
    {
        var side = (int)position.Side;
        var piece = move.Piece();
        var sourceSquare = move.SourceSquare();
        var targetSquare = move.TargetSquare();

        if (!IsPieceFromSide(piece, side)
            || position.Board[sourceSquare] != piece
            || sourceSquare == targetSquare)
        {
            return false;
        }

        var specialMove = move.SpecialMoveFlag();
        if (specialMove == SpecialMoveType.ShortCastle || specialMove == SpecialMoveType.LongCastle)
        {
            return IsPseudoLegalCastlingMove(position, move, oppositeSideAttacks);
        }

        if (specialMove == SpecialMoveType.EnPassant)
        {
            if (!IsPseudoLegalPawnMove(position, move, allowOnlyEnPassant: true))
            {
                return false;
            }

            var pawnPush = Utils.PawhPushSquare((int)side);
            var capturedSquare = targetSquare - pawnPush;

            return (BoardSquare)targetSquare == position.EnPassant
                && position.Board[targetSquare] == (int)Piece.None
                && IsOpponentPiece(position.Board[capturedSquare], side);
        }

        var targetPiece = position.Board[targetSquare];
        if (targetPiece != (int)Piece.None && IsPieceFromSide(targetPiece, side))
        {
            return false;
        }

        if (move.CapturedPiece() == (int)Piece.None
            && targetPiece != (int)Piece.None)
        {
            return false;
        }

        if (move.CapturedPiece() != (int)Piece.None
            && !IsOpponentPiece(targetPiece, side))
        {
            return false;
        }

        return piece switch
        {
            (int)Piece.P or (int)Piece.p => IsPseudoLegalPawnMove(position, move, allowOnlyEnPassant: false),
            _ => IsPseudoLegalPieceMove(position, move),
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPseudoLegalPieceMove(Position position, Move move)
    {
        var piece = move.Piece();
        var sourceSquare = move.SourceSquare();
        var targetSquare = move.TargetSquare();
        var occupancy = position.OccupancyBitboards[(int)Side.Both];

        return PieceAttacks(piece, sourceSquare, occupancy).GetBit(targetSquare);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPseudoLegalPawnMove(Position position, Move move, bool allowOnlyEnPassant)
    {
        var side = (int)position.Side;
        var sourceSquare = move.SourceSquare();
        var targetSquare = move.TargetSquare();
        var pawnPush = Utils.PawhPushSquare(side);

        var occupancy = position.OccupancyBitboards[(int)Side.Both];
        var oppositeSide = Utils.OppositeSide(side);
        var oppositeSidePieces = position.OccupancyBitboards[oppositeSide];

        var sourceRank = sourceSquare >> 3;
        var targetRank = targetSquare >> 3;
        var isPromotion = move.IsPromotion();

        if (isPromotion)
        {
            if (targetRank != 0 && targetRank != 7)
            {
                return false;
            }

            var promotedPiece = move.PromotedPiece();
            if (!IsPieceFromSide(promotedPiece, side)
                || promotedPiece == (int)Piece.P || promotedPiece == (int)Piece.p
                || promotedPiece == (int)Piece.K || promotedPiece == (int)Piece.k)
            {
                return false;
            }
        }
        else if (targetRank == 0 || targetRank == 7)
        {
            return false;
        }

        var attackMask = Attacks.PawnAttacks(side, sourceSquare);
        if (attackMask.GetBit(targetSquare))
        {
            if (allowOnlyEnPassant)
            {
                return (BoardSquare)targetSquare == position.EnPassant;
            }

            return oppositeSidePieces.GetBit(targetSquare);
        }

        if (allowOnlyEnPassant)
        {
            return false;
        }

        if (targetSquare == sourceSquare + pawnPush)
        {
            return !occupancy.GetBit(targetSquare);
        }

        if (targetSquare == sourceSquare + (2 * pawnPush)
            && (sourceRank == 1 || sourceRank == 6)
            && !occupancy.GetBit(sourceSquare + pawnPush)
            && !occupancy.GetBit(targetSquare))
        {
            return move.IsDoublePawnPush();
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPseudoLegalCastlingMove(Position position, Move move, Bitboard oppositeSideAttacks)
    {
        var side = position.Side;
        var castlingRights = position.Castle;
        var occupancy = position.OccupancyBitboards[(int)Side.Both];

        if (side == Side.White)
        {
            if (move == position.WhiteShortCastle)
            {
                return (castlingRights & (int)CastlingRights.WK) != default
                    && (occupancy & position.KingsideCastlingFreeSquares[(int)Side.White]).Empty()
                    && !position.AreSquaresAttacked(position.KingsideCastlingNonAttackedSquares[(int)Side.White], Side.Black, oppositeSideAttacks);
            }

            if (move == position.WhiteLongCastle)
            {
                return (castlingRights & (int)CastlingRights.WQ) != default
                    && (occupancy & position.QueensideCastlingFreeSquares[(int)Side.White]).Empty()
                    && !position.AreSquaresAttacked(position.QueensideCastlingNonAttackedSquares[(int)Side.White], Side.Black, oppositeSideAttacks);
            }
        }
        else
        {
            if (move == position.BlackShortCastle)
            {
                return (castlingRights & (int)CastlingRights.BK) != default
                    && (occupancy & position.KingsideCastlingFreeSquares[(int)Side.Black]).Empty()
                    && !position.AreSquaresAttacked(position.KingsideCastlingNonAttackedSquares[(int)Side.Black], Side.White, oppositeSideAttacks);
            }

            if (move == position.BlackLongCastle)
            {
                return (castlingRights & (int)CastlingRights.BQ) != default
                    && (occupancy & position.QueensideCastlingFreeSquares[(int)Side.Black]).Empty()
                    && !position.AreSquaresAttacked(position.QueensideCastlingNonAttackedSquares[(int)Side.Black], Side.White, oppositeSideAttacks);
            }
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPieceFromSide(int piece, int side)
    {
        var offset = Utils.PieceOffset(side);
        var p = piece - offset;

        return p >= (int)Piece.P && p <= (int)Piece.K;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsOpponentPiece(int piece, int side)
    {
        return piece != (int)Piece.None && !IsPieceFromSide(piece, side);
    }
}
