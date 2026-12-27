#if DEBUG
using System.Buffers;
#endif
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using static Lynx.EvaluationConstants;
using static Lynx.EvaluationPSQTs;

namespace Lynx.Model;

public unsafe partial class Position : IDisposable
{
    /// <summary>
    /// Backs up internal arrays: <see cref="PieceBitboards"/>, <see cref="OccupancyBitboards"/>, <see cref="NonPawnHash"/>, <see cref="Board"/>,
    /// the castling masks (<see cref="KingsideCastlingFreeSquares"/>, etc.) and <see cref="_castlingRightsUpdateConstants"/>
    /// </summary>
    private readonly ulong[] _internalArrayStorage;

    private const int OccupancyBitboardsOffset = PieceBitboardsLength;
    private const int NonPawnHashOffset = OccupancyBitboardsOffset + OccupancyBitboardsLength;
    private const int BoardOffset = NonPawnHashOffset + NonPawnHashLength;
    private const int KingsideCastlingFreeSquaresOffset = BoardOffset + (BoardLength * sizeof(int) / sizeof(ulong));
    private const int KingsideCastlingNonAttackedSquaresOffset = KingsideCastlingFreeSquaresOffset + CastlingSquaresLength;
    private const int QueensideCastlingFreeSquaresOffset = KingsideCastlingNonAttackedSquaresOffset + CastlingSquaresLength;
    private const int QueensideCastlingNonAttackedSquaresOffset = QueensideCastlingFreeSquaresOffset + CastlingSquaresLength;
    private const int CastlingRightsUpdateConstantsOffset = QueensideCastlingNonAttackedSquaresOffset + CastlingSquaresLength;
    private const int StorageLength = CastlingRightsUpdateConstantsOffset + (CastlingRightsUpdateConstantsLength * sizeof(byte) / sizeof(ulong));

    private bool _disposedValue;

    #pragma warning disable IDE1006 // Naming Styles
    internal int IncrementalEvalAccumulator;
    internal int IncrementalPhaseAccumulator;
    internal bool IsIncrementalEval;
    #pragma warning restore IDE1006 // Naming Styles

    private ulong _uniqueIdentifier;
    private ulong _kingPawnUniqueIdentifier;

#pragma warning disable CA1051
    public const int NonPawnHashLength = 2;
    public readonly ulong* NonPawnHash;

    private ulong _minorHash;
    private ulong _majorHash;

    public const int PieceBitboardsLength = 12;
    public readonly Bitboard* PieceBitboards;

    public const int OccupancyBitboardsLength = 3;
    public readonly Bitboard* OccupancyBitboards;

    public const int BoardLength = 64;
    public readonly int* Board;
#pragma warning restore CA1051

    private byte _castle;

    private const int CastlingRightsUpdateConstantsLength = 64;
    private readonly byte* _castlingRightsUpdateConstants;

    public const int CastlingSquaresLength = 2;

#pragma warning disable CA1051
    public readonly ulong* KingsideCastlingFreeSquares;
    public readonly ulong* KingsideCastlingNonAttackedSquares;
    public readonly ulong* QueensideCastlingFreeSquares;
    public readonly ulong* QueensideCastlingNonAttackedSquares;

#pragma warning disable IDE1006 // Naming Styles
    internal int WhiteShortCastle;
    internal int WhiteLongCastle;
    internal int BlackShortCastle;
    internal int BlackLongCastle;
#pragma warning restore IDE1006 // Naming Styles
#pragma warning restore CA1051

#if DEBUG
    private readonly int[] _initialKingsideRookSquares;
    private readonly int[] _initialQueensideRookSquares;
    private readonly int[] _initialKingSquares;
#endif

    private BoardSquare _enPassant;
    private Side _side;

#pragma warning disable RCS1085 // Use auto-implemented property

    public ulong UniqueIdentifier => _uniqueIdentifier;
    public ulong KingPawnUniqueIdentifier => _kingPawnUniqueIdentifier;
    public ulong MinorHash => _minorHash;
    public ulong MajorHash => _majorHash;

    public Side Side => _side;
    public BoardSquare EnPassant => _enPassant;

    /// <summary>
    /// See <see cref="<CastlingRights"/>
    /// </summary>
    public byte Castle { get => _castle; }

#pragma warning restore RCS1085 // Use auto-implemented property

    public Bitboard Queens
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => PieceBitboards[(int)Piece.Q] | PieceBitboards[(int)Piece.q];
    }

    public Bitboard Rooks
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => PieceBitboards[(int)Piece.R] | PieceBitboards[(int)Piece.r];
    }

    public Bitboard Bishops
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => PieceBitboards[(int)Piece.B] | PieceBitboards[(int)Piece.b];
    }

    public Bitboard Knights
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => PieceBitboards[(int)Piece.N] | PieceBitboards[(int)Piece.n];
    }

    public Bitboard Kings
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => PieceBitboards[(int)Piece.K] | PieceBitboards[(int)Piece.k];
    }

    public int WhiteKingSquare
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => PieceBitboards[(int)Piece.K].GetLS1BIndex();
    }

    public int BlackKingSquare
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => PieceBitboards[(int)Piece.k].GetLS1BIndex();
    }

    public int InitialKingSquare(int side) =>
        side == (int)Side.White
            ? WhiteShortCastle.SourceSquare()
            : BlackShortCastle.SourceSquare();

    private Position()
    {
        // Allocate _internalArrayStorage backing all arrays (independent copy, avoids sharing state)
        _internalArrayStorage = GC.AllocateArray<ulong>(StorageLength, pinned: true);
        var storage = (ulong*)System.Runtime.CompilerServices.Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_internalArrayStorage));
        PieceBitboards = storage;
        OccupancyBitboards = storage + OccupancyBitboardsOffset;
        NonPawnHash = storage + NonPawnHashOffset;
        Board = (int*)(storage + BoardOffset);
        KingsideCastlingFreeSquares = storage + KingsideCastlingFreeSquaresOffset;
        KingsideCastlingNonAttackedSquares = storage + KingsideCastlingNonAttackedSquaresOffset;
        QueensideCastlingFreeSquares = storage + QueensideCastlingFreeSquaresOffset;
        QueensideCastlingNonAttackedSquares = storage + QueensideCastlingNonAttackedSquaresOffset;
        _castlingRightsUpdateConstants = (byte*)(storage + CastlingRightsUpdateConstantsOffset);

#if DEBUG
        _initialKingSquares = ArrayPool<int>.Shared.Rent(2);
        _initialKingsideRookSquares = ArrayPool<int>.Shared.Rent(2);
        _initialQueensideRookSquares = ArrayPool<int>.Shared.Rent(2);
#endif
    }

    /// <summary>
    /// Beware, half move counter isn't take into account
    /// Use alternative constructor instead and set it externally if relevant
    /// </summary>
    public Position(string fen)
        : this()
    {
        PopulateFrom(fen);
    }

    /// <summary>
    /// Clone constructor
    /// </summary>
    public Position(Position position)
        : this()
    {
        ResetTo(position);
    }

    /// <summary>
    /// Approximation of <see cref="UniqueIdentifier"/> after <paramref name="move"/> is made.
    /// Exact other than for castling moves, changes in castling rights, double pawn pushes and en passant.
    /// Inspired by Lizard
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong NextUniqueIdentifier(Move move)
    {
        var piece = move.Piece();
        var promotedPiece = move.PromotedPiece();
        var newPiece = promotedPiece != default ? promotedPiece : piece;
        var targetSquare = move.TargetSquare();
        var capturedPiece = move.CapturedPiece();

        var key = _uniqueIdentifier
            ^ ZobristTable.SideHash()
            ^ ZobristTable.PieceHash(move.SourceSquare(), piece)
            ^ ZobristTable.PieceHash(targetSquare, newPiece)
            ^ ZobristTable.EnPassantHash((int)_enPassant);

        if (capturedPiece != (int)Piece.None)
        {
            key ^= ZobristTable.PieceHash(targetSquare, capturedPiece);
        }

        return key;
    }

    public ParseFENResult PopulateFrom(ReadOnlySpan<char> fen)
    {
        var parsedFEN = FENParser.ParseFEN(fen,
            new Span<Bitboard>(PieceBitboards, PieceBitboardsLength),
            new Span<Bitboard>(OccupancyBitboards, OccupancyBitboardsLength),
            new Span<int>(Board, BoardLength));

        _side = parsedFEN.Side;
        _castle = parsedFEN.Castle;
        _enPassant = parsedFEN.EnPassant;

#pragma warning disable S3366 // "this" should not be exposed from constructors
        NonPawnHash[(int)Side.White] = ZobristTable.NonPawnSideHash(this, (int)Side.White);
        NonPawnHash[(int)Side.Black] = ZobristTable.NonPawnSideHash(this, (int)Side.Black);

        _minorHash = ZobristTable.MinorHash(this);
        _majorHash = ZobristTable.MajorHash(this);
        _kingPawnUniqueIdentifier = ZobristTable.KingPawnHash(this);

        _uniqueIdentifier = ZobristTable.PositionHash(this, _kingPawnUniqueIdentifier, NonPawnHash[(int)Side.White], NonPawnHash[(int)Side.Black]);

        Debug.Assert(_uniqueIdentifier == ZobristTable.PositionHash(this));
#pragma warning restore S3366 // "this" should not be exposed from constructors

        IsIncrementalEval = false;

        new Span<byte>(_castlingRightsUpdateConstants, CastlingRightsUpdateConstantsLength).Fill(Constants.NoUpdateCastlingRight);

        var whiteKingSquare = WhiteKingSquare;
        var blackKingSquare = BlackKingSquare;

        _castlingRightsUpdateConstants[whiteKingSquare] = Constants.WhiteKingCastlingRight;
        _castlingRightsUpdateConstants[blackKingSquare] = Constants.BlackKingCastlingRight;

        KingsideCastlingNonAttackedSquares[(int)Side.White] = BitboardExtensions.MaskBetweenTwoSquaresSameRankInclusive(whiteKingSquare, Constants.WhiteKingShortCastleSquare);
        KingsideCastlingNonAttackedSquares[(int)Side.Black] = BitboardExtensions.MaskBetweenTwoSquaresSameRankInclusive(blackKingSquare, Constants.BlackKingShortCastleSquare);

        QueensideCastlingNonAttackedSquares[(int)Side.White] = BitboardExtensions.MaskBetweenTwoSquaresSameRankInclusive(whiteKingSquare, Constants.WhiteKingLongCastleSquare);
        QueensideCastlingNonAttackedSquares[(int)Side.Black] = BitboardExtensions.MaskBetweenTwoSquaresSameRankInclusive(blackKingSquare, Constants.BlackKingLongCastleSquare);

        var castlingData = parsedFEN.CastlingData;

        // Free masks could be simplified/hardcoded for standard chess, see FreeAndNonAttackedSquares
        new Span<ulong>(KingsideCastlingFreeSquares, CastlingSquaresLength).Clear();

        var whiteKingsideRook = castlingData.WhiteKingsideRook;
        if (whiteKingsideRook != CastlingData.DefaultValues)
        {
            _castlingRightsUpdateConstants[whiteKingsideRook] = Constants.WhiteKingSideRookCastlingRight;

            var whiteKingsideFreeMask = KingsideCastlingNonAttackedSquares[(int)Side.White]
                | BitboardExtensions.MaskBetweenTwoSquaresSameRankInclusive(whiteKingsideRook, Constants.WhiteRookShortCastleSquare);
            whiteKingsideFreeMask.PopBit(whiteKingSquare);
            whiteKingsideFreeMask.PopBit(whiteKingsideRook);

            KingsideCastlingFreeSquares[(int)Side.White] = whiteKingsideFreeMask;
        }

        var whiteQueensideRook = castlingData.WhiteQueensideRook;
        if (whiteQueensideRook != CastlingData.DefaultValues)
        {
            _castlingRightsUpdateConstants[whiteQueensideRook] = Constants.WhiteQueenSideRookCastlingRight;

            var whiteQueensideFreeMask = QueensideCastlingNonAttackedSquares[(int)Side.White]
                | BitboardExtensions.MaskBetweenTwoSquaresSameRankInclusive(whiteQueensideRook, Constants.WhiteRookLongCastleSquare);
            whiteQueensideFreeMask.PopBit(whiteKingSquare);
            whiteQueensideFreeMask.PopBit(whiteQueensideRook);

            QueensideCastlingFreeSquares[(int)Side.White] = whiteQueensideFreeMask;
        }

        var blackKingsideRook = castlingData.BlackKingsideRook;
        if (blackKingsideRook != CastlingData.DefaultValues)
        {
            _castlingRightsUpdateConstants[blackKingsideRook] = Constants.BlackKingSideRookCastlingRight;

            var blackKingsideFreeMask = KingsideCastlingNonAttackedSquares[(int)Side.Black]
                | BitboardExtensions.MaskBetweenTwoSquaresSameRankInclusive(blackKingsideRook, Constants.BlackRookShortCastleSquare);
            blackKingsideFreeMask.PopBit(blackKingSquare);
            blackKingsideFreeMask.PopBit(blackKingsideRook);

            KingsideCastlingFreeSquares[(int)Side.Black] = blackKingsideFreeMask;
        }

        var blackQueensideRook = castlingData.BlackQueensideRook;
        if (blackQueensideRook != CastlingData.DefaultValues)
        {
            _castlingRightsUpdateConstants[blackQueensideRook] = Constants.BlackQueenSideRookCastlingRight;

            var blackQueensideFreeMask = QueensideCastlingNonAttackedSquares[(int)Side.Black]
                | BitboardExtensions.MaskBetweenTwoSquaresSameRankInclusive(blackQueensideRook, Constants.BlackRookLongCastleSquare);
            blackQueensideFreeMask.PopBit(blackKingSquare);
            blackQueensideFreeMask.PopBit(blackQueensideRook);

            QueensideCastlingFreeSquares[(int)Side.Black] = blackQueensideFreeMask;
        }

        // Usual encoding for standard chess, King to target square
        if (!Configuration.EngineSettings.IsChess960)
        {
            if ((_castle & (int)CastlingRights.WK) != default)
            {
                WhiteShortCastle = MoveExtensions.EncodeShortCastle(Constants.InitialWhiteKingSquare, Constants.WhiteKingShortCastleSquare, (int)Piece.K);
            }

            if ((_castle & (int)CastlingRights.WQ) != default)
            {
                WhiteLongCastle = MoveExtensions.EncodeLongCastle(Constants.InitialWhiteKingSquare, Constants.WhiteKingLongCastleSquare, (int)Piece.K);
            }

            if ((_castle & (int)CastlingRights.BK) != default)
            {
                BlackShortCastle = MoveExtensions.EncodeShortCastle(Constants.InitialBlackKingSquare, Constants.BlackKingShortCastleSquare, (int)Piece.k);
            }

            if ((_castle & (int)CastlingRights.BQ) != default)
            {
                BlackLongCastle = MoveExtensions.EncodeLongCastle(Constants.InitialBlackKingSquare, Constants.BlackKingLongCastleSquare, (int)Piece.k);
            }
        }
        // KxR encoding for DFRC
        else
        {
            if ((_castle & (int)CastlingRights.WK) != default)
            {
                Debug.Assert(whiteKingsideRook != CastlingData.DefaultValues);

                WhiteShortCastle = MoveExtensions.EncodeShortCastle(whiteKingSquare, whiteKingsideRook, (int)Piece.K);
            }

            if ((_castle & (int)CastlingRights.WQ) != default)
            {
                Debug.Assert(whiteQueensideRook != CastlingData.DefaultValues);

                WhiteLongCastle = MoveExtensions.EncodeLongCastle(whiteKingSquare, whiteQueensideRook, (int)Piece.K);
            }

            if ((_castle & (int)CastlingRights.BK) != default)
            {
                Debug.Assert(blackKingsideRook != CastlingData.DefaultValues);

                BlackShortCastle = MoveExtensions.EncodeShortCastle(blackKingSquare, blackKingsideRook, (int)Piece.k);
            }

            if ((_castle & (int)CastlingRights.BQ) != default)
            {
                Debug.Assert(blackQueensideRook != CastlingData.DefaultValues);

                BlackLongCastle = MoveExtensions.EncodeLongCastle(blackKingSquare, blackQueensideRook, (int)Piece.k);
            }
        }

#if DEBUG
        _initialKingSquares[(int)Side.White] = whiteKingSquare;
        _initialKingSquares[(int)Side.Black] = blackKingSquare;

        if ((_castle & (int)CastlingRights.WK) != default)
        {
            _initialKingsideRookSquares[(int)Side.White] = whiteKingsideRook;
        }

        if ((_castle & (int)CastlingRights.BK) != default)
        {
            _initialKingsideRookSquares[(int)Side.Black] = blackKingsideRook;
        }

        if ((_castle & (int)CastlingRights.WQ) != default)
        {
            _initialQueensideRookSquares[(int)Side.White] = whiteQueensideRook;
        }

        if ((_castle & (int)CastlingRights.BQ) != default)
        {
            _initialQueensideRookSquares[(int)Side.Black] = blackQueensideRook;
        }
#endif

        Validate();

        return parsedFEN;
    }

    public void ResetTo(Position position)
    {
        _uniqueIdentifier = position._uniqueIdentifier;
        _kingPawnUniqueIdentifier = position._kingPawnUniqueIdentifier;
        _minorHash = position._minorHash;
        _majorHash = position._majorHash;

        position._internalArrayStorage.AsSpan().CopyTo(_internalArrayStorage);

        _side = position._side;
        _castle = position._castle;
        _enPassant = position._enPassant;

        IsIncrementalEval = position.IsIncrementalEval;
        IncrementalEvalAccumulator = position.IncrementalEvalAccumulator;
        IncrementalPhaseAccumulator = position.IncrementalPhaseAccumulator;

        WhiteShortCastle = position.WhiteShortCastle;
        WhiteLongCastle = position.WhiteLongCastle;
        BlackShortCastle = position.BlackShortCastle;
        BlackLongCastle = position.BlackLongCastle;

#if DEBUG
        _initialKingSquares[(int)Side.White] = position._initialKingSquares[(int)Side.White];
        _initialKingSquares[(int)Side.Black] = position._initialKingSquares[(int)Side.Black];

        _initialKingsideRookSquares[(int)Side.White] = position._initialKingsideRookSquares[(int)Side.White];
        _initialKingsideRookSquares[(int)Side.Black] = position._initialKingsideRookSquares[(int)Side.Black];

        _initialQueensideRookSquares[(int)Side.White] = position._initialQueensideRookSquares[(int)Side.White];
        _initialQueensideRookSquares[(int)Side.Black] = position._initialQueensideRookSquares[(int)Side.Black];
#endif

        Validate();
    }

    #region Move making

#if LYNX_MONO
    [MethodImpl(MethodImplOptions.NoInlining)]
#else
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
    public GameState MakeMove(Move move)
    {
        Debug.Assert(ZobristTable.PositionHash(this) == _uniqueIdentifier);
        Debug.Assert(ZobristTable.NonPawnSideHash(this, (int)Side.White) == NonPawnHash[(int)Side.White]);
        Debug.Assert(ZobristTable.NonPawnSideHash(this, (int)Side.Black) == NonPawnHash[(int)Side.Black]);
        Debug.Assert(ZobristTable.MinorHash(this) == _minorHash);
        Debug.Assert(ZobristTable.MajorHash(this) == _majorHash);

        var gameState = new GameState(this);

        var oldSide = (int)_side;
        var offset = Utils.PieceOffset(oldSide);
        var oppositeSide = Utils.OppositeSide(oldSide);

        int sourceSquare = move.SourceSquare();
        int targetSquare = move.TargetSquare();
        int piece = move.Piece();
        int promotedPiece = move.PromotedPiece();

        var newPiece = piece;
        int extraPhaseIfIncremental = 0;
        if (promotedPiece != default)
        {
            newPiece = promotedPiece;

            Debug.Assert((uint)promotedPiece < 12);
            extraPhaseIfIncremental = EvaluationTablesPinned.GamePhaseByPiece[promotedPiece]; // - GamePhaseByPiece[piece];
        }

        Debug.Assert((uint)sourceSquare < BoardLength);
        Debug.Assert((uint)targetSquare < BoardLength);
        Debug.Assert((uint)piece < PieceBitboardsLength);
        Debug.Assert((uint)newPiece < PieceBitboardsLength);

        PieceBitboards[piece].PopBit(sourceSquare);
        OccupancyBitboards[oldSide].PopBit(sourceSquare);
        Board[sourceSquare] = (int)Piece.None;

        PieceBitboards[newPiece].SetBit(targetSquare);
        OccupancyBitboards[oldSide].SetBit(targetSquare);
        Board[targetSquare] = newPiece;

        var sourcePieceHash = ZobristTable.PieceHash(sourceSquare, piece);
        var targetPieceHash = ZobristTable.PieceHash(targetSquare, newPiece);
        var fullPieceMovementHash = sourcePieceHash ^ targetPieceHash;

        _uniqueIdentifier ^=
            ZobristTable.SideHash()
            ^ fullPieceMovementHash
            ^ ZobristTable.EnPassantHash((int)_enPassant)            // We clear the existing enpassant square, if any
            ^ ZobristTable.CastleHash(_castle);                      // We clear the existing castle rights

        if (piece == (int)Piece.P || piece == (int)Piece.p)
        {
            _kingPawnUniqueIdentifier ^= sourcePieceHash;       // We remove pawn from start square

            if (promotedPiece == default)
            {
                _kingPawnUniqueIdentifier ^= targetPieceHash;   // We add pawn again to end square
            }
            else
            {
                // In case of promotion, the promoted piece won't be a pawn or a king, so no need to update the KingPawn hash with it, just to remove the pawn (done right above)
                // We do need to update the NonPawn hash
                NonPawnHash[oldSide] ^= targetPieceHash;       // We add piece piece to the end square

                if (Utils.IsMinorPiece(newPiece))
                {
                    _minorHash ^= targetPieceHash;
                }
                else if (Utils.IsMajorPiece(newPiece))
                {
                    _majorHash ^= targetPieceHash;
                }
            }
        }
        else
        {
            NonPawnHash[oldSide] ^= fullPieceMovementHash;

            if (piece == (int)Piece.K || piece == (int)Piece.k)
            {
                // King (and castling) moves require calculating king buckets twice and recalculating all related parameters, so skipping incremental eval for those cases for now
                // No need to check for move.IsCastle(), see CastlingMovesAreKingMoves test
                IsIncrementalEval = false;

                _kingPawnUniqueIdentifier ^= fullPieceMovementHash;
            }
            else if (Utils.IsMinorPiece(piece))
            {
                _minorHash ^= fullPieceMovementHash;
            }
            else if (Utils.IsMajorPiece(piece))
            {
                _majorHash ^= fullPieceMovementHash;
            }
        }

        _enPassant = BoardSquare.noSquare;

        var sameSideBucket = -1;
        var oppositeSideBucket = -1;

        if (IsIncrementalEval)
        {
            var whiteKing = PieceBitboards[(int)Piece.K].GetLS1BIndex();
            var blackKing = PieceBitboards[(int)Piece.k].GetLS1BIndex();
            var whiteBucket = PSQTBucketLayout[whiteKing];
            var blackBucket = PSQTBucketLayout[blackKing ^ 56];

            sameSideBucket = whiteBucket;
            oppositeSideBucket = blackBucket;
            if (_side == Side.Black)
            {
                (sameSideBucket, oppositeSideBucket) = (oppositeSideBucket, sameSideBucket);
            }

            IncrementalEvalAccumulator -= PSQT(sameSideBucket, oppositeSideBucket, piece, sourceSquare);
            IncrementalEvalAccumulator += PSQT(sameSideBucket, oppositeSideBucket, newPiece, targetSquare);

            IncrementalPhaseAccumulator += extraPhaseIfIncremental;
        }

        var capturedPiece = (int)Piece.None;
        var capturedSquare = (int)BoardSquare.noSquare;

        switch (move.SpecialMoveFlag())
        {
            case SpecialMoveType.None:
                {
                    capturedPiece = move.CapturedPiece();

                    if (capturedPiece != (int)Piece.None)
                    {
                        Debug.Assert((uint)capturedPiece < PieceBitboardsLength);

                        capturedSquare = targetSquare;

                        PieceBitboards[capturedPiece].PopBit(capturedSquare);
                        OccupancyBitboards[oppositeSide].PopBit(capturedSquare);

                        var capturedPieceHash = ZobristTable.PieceHash(capturedSquare, capturedPiece);
                        _uniqueIdentifier ^= capturedPieceHash;

                        // Kings can't be captured
                        if (capturedPiece == (int)Piece.P || capturedPiece == (int)Piece.p)
                        {
                            _kingPawnUniqueIdentifier ^= capturedPieceHash;
                        }
                        else
                        {
                            NonPawnHash[oppositeSide] ^= capturedPieceHash;

                            if (Utils.IsMinorPiece(capturedPiece))
                            {
                                _minorHash ^= capturedPieceHash;
                            }
                            else if (Utils.IsMajorPiece(capturedPiece))
                            {
                                _majorHash ^= capturedPieceHash;
                            }
                        }
                    }

                    break;
                }
            case SpecialMoveType.DoublePawnPush:
                {
                    var pawnPush = Utils.PawhPushSquare(oldSide);
                    var enPassantSquare = sourceSquare + pawnPush;
                    Utils.Assert(Constants.EnPassantCaptureSquares.Length > enPassantSquare && Constants.EnPassantCaptureSquares[enPassantSquare] != 0, $"Unexpected en passant square : {(BoardSquare)enPassantSquare}");

                    _enPassant = (BoardSquare)enPassantSquare;
                    _uniqueIdentifier ^= ZobristTable.EnPassantHash(enPassantSquare);

                    break;
                }
            case SpecialMoveType.ShortCastle:
                {
                    var rookSourceSquare = Configuration.EngineSettings.IsChess960
                        ? targetSquare
                        : Utils.ShortCastleRookSourceSquare(oldSide);
                    var rookTargetSquare = Utils.ShortCastleRookTargetSquare(oldSide);
                    var rookIndex = (int)Piece.R + offset;

                    PieceBitboards[rookIndex].PopBit(rookSourceSquare);

                    var kingTargetSquare = Utils.KingShortCastleSquare(oldSide);

                    if (Configuration.EngineSettings.IsChess960)
                    {
                        // In DFRC castling moves are encoded as KxR, so the target square in the move isn't really the king target square
                        // We need to revert the incorrect changes + apply the right ones
                        // This could be avoided by adding a branch above for all moves and set the right target square for DFRC
                        // But that hurts performance, see https://github.com/lynx-chess/Lynx/pull/2043
                        PieceBitboards[newPiece].PopBit(targetSquare);
                        OccupancyBitboards[oldSide].PopBit(targetSquare);
                        Board[targetSquare] = (int)Piece.None;
                        var hashToRevert = ZobristTable.PieceHash(targetSquare, newPiece);

                        PieceBitboards[newPiece].SetBit(kingTargetSquare);
                        OccupancyBitboards[oldSide].SetBit(kingTargetSquare);
                        Board[kingTargetSquare] = newPiece;
                        var hashToApply = ZobristTable.PieceHash(kingTargetSquare, newPiece);

                        var hashFix = hashToRevert ^ hashToApply;

                        _uniqueIdentifier ^= hashFix;
                        NonPawnHash[oldSide] ^= hashFix;
                        _kingPawnUniqueIdentifier ^= hashFix;
                    }

                    // In DFRC the square where the rook was could be occupied by the king after castling
                    // This guard could maybe be removed if we ever move the Sets after the switch, same as we did in Unmake
                    if (rookSourceSquare != kingTargetSquare)
                    {
                        OccupancyBitboards[oldSide].PopBit(rookSourceSquare);
                        Board[rookSourceSquare] = (int)Piece.None;
                    }

                    PieceBitboards[rookIndex].SetBit(rookTargetSquare);
                    OccupancyBitboards[oldSide].SetBit(rookTargetSquare);
                    Board[rookTargetSquare] = rookIndex;

                    var hashChange = ZobristTable.PieceHash(rookSourceSquare, rookIndex)
                        ^ ZobristTable.PieceHash(rookTargetSquare, rookIndex);

                    _uniqueIdentifier ^= hashChange;
                    NonPawnHash[oldSide] ^= hashChange;
                    _majorHash ^= hashChange;

                    break;
                }
            case SpecialMoveType.LongCastle:
                {
                    var rookSourceSquare = Configuration.EngineSettings.IsChess960
                        ? targetSquare
                        : Utils.LongCastleRookSourceSquare(oldSide);
                    var rookTargetSquare = Utils.LongCastleRookTargetSquare(oldSide);
                    var rookIndex = (int)Piece.R + offset;

                    PieceBitboards[rookIndex].PopBit(rookSourceSquare);

                    var kingTargetSquare = Utils.KingLongCastleSquare(oldSide);

                    if (Configuration.EngineSettings.IsChess960)
                    {
                        // In DFRC castling moves are encoded as KxR, so the target square in the move isn't really the king target square
                        // We need to revert the incorrect changes + apply the right ones
                        // This could be avoided by adding a branch above for all moves and set the right target square for DFRC
                        // But that hurts performance, see https://github.com/lynx-chess/Lynx/pull/2043
                        PieceBitboards[newPiece].PopBit(targetSquare);
                        OccupancyBitboards[oldSide].PopBit(targetSquare);
                        Board[targetSquare] = (int)Piece.None;
                        var hashToRevert = ZobristTable.PieceHash(targetSquare, newPiece);

                        PieceBitboards[newPiece].SetBit(kingTargetSquare);
                        OccupancyBitboards[oldSide].SetBit(kingTargetSquare);
                        Board[kingTargetSquare] = newPiece;
                        var hashToApply = ZobristTable.PieceHash(kingTargetSquare, newPiece);

                        var hashFix = hashToRevert ^ hashToApply;

                        _uniqueIdentifier ^= hashFix;
                        NonPawnHash[oldSide] ^= hashFix;
                        _kingPawnUniqueIdentifier ^= hashFix;
                    }

                    // In DFRC the square where the rook was could be occupied by the king after castling
                    // This guard could maybe be removed if we ever move the Sets after the switch, same as we did in Unmake
                    if (rookSourceSquare != kingTargetSquare)
                    {
                        OccupancyBitboards[oldSide].PopBit(rookSourceSquare);
                        Board[rookSourceSquare] = (int)Piece.None;
                    }

                    PieceBitboards[rookIndex].SetBit(rookTargetSquare);
                    OccupancyBitboards[oldSide].SetBit(rookTargetSquare);
                    Board[rookTargetSquare] = rookIndex;

                    var hashChange = ZobristTable.PieceHash(rookSourceSquare, rookIndex)
                        ^ ZobristTable.PieceHash(rookTargetSquare, rookIndex);

                    _uniqueIdentifier ^= hashChange;
                    NonPawnHash[oldSide] ^= hashChange;
                    _majorHash ^= hashChange;

                    break;
                }
            case SpecialMoveType.EnPassant:
                {
                    var oppositePawnIndex = (int)Piece.p - offset;

                    capturedSquare = Constants.EnPassantCaptureSquares[targetSquare];
                    capturedPiece = oppositePawnIndex;
                    Utils.Assert(PieceBitboards[oppositePawnIndex].GetBit(capturedSquare), $"Expected {(Side)oppositeSide} pawn in {capturedSquare}");

                    PieceBitboards[capturedPiece].PopBit(capturedSquare);
                    OccupancyBitboards[oppositeSide].PopBit(capturedSquare);
                    Board[capturedSquare] = (int)Piece.None;

                    var capturedPawnHash = ZobristTable.PieceHash(capturedSquare, capturedPiece);
                    _uniqueIdentifier ^= capturedPawnHash;
                    _kingPawnUniqueIdentifier ^= capturedPawnHash;

                    break;
                }
        }

        // For captures and en-passant
        if (IsIncrementalEval && capturedPiece != (int)Piece.None)
        {
            Debug.Assert((uint)capturedPiece < 12);

            IncrementalEvalAccumulator -= PSQT(oppositeSideBucket, sameSideBucket, capturedPiece, capturedSquare);
            IncrementalPhaseAccumulator -= EvaluationTablesPinned.GamePhaseByPiece[capturedPiece];
        }

        _side = (Side)oppositeSide;
        OccupancyBitboards[2] = OccupancyBitboards[1] | OccupancyBitboards[0];

        // Updating castling rights
        Debug.Assert((uint)sourceSquare < CastlingRightsUpdateConstantsLength);
        Debug.Assert((uint)targetSquare < CastlingRightsUpdateConstantsLength);

        _castle &= _castlingRightsUpdateConstants[sourceSquare];
        _castle &= _castlingRightsUpdateConstants[targetSquare];

        _uniqueIdentifier ^= ZobristTable.CastleHash(_castle);

        Debug.Assert(ZobristTable.PositionHash(this) == _uniqueIdentifier);
        Debug.Assert(ZobristTable.NonPawnSideHash(this, (int)Side.White) == NonPawnHash[(int)Side.White]);
        Debug.Assert(ZobristTable.NonPawnSideHash(this, (int)Side.Black) == NonPawnHash[(int)Side.Black]);
        Debug.Assert(ZobristTable.MinorHash(this) == _minorHash);
        Debug.Assert(ZobristTable.MajorHash(this) == _majorHash);
        Debug.Assert(Math.Min(MaxPhase, PhaseFromScratch()) == Phase());

        // KingPawn hash assert won't work due to PassedPawnBonusNoEnemiesAheadBonus
        //Debug.Assert(ZobristTable.PawnKingHash(this) != _kingPawnUniqueIdentifier && WasProduceByAValidMove());

        return gameState;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void UnmakeMove(Move move, GameState gameState)
    {
        var oppositeSide = (int)_side;
        var side = Utils.OppositeSide(oppositeSide);
        _side = (Side)side;
        var offset = Utils.PieceOffset(side);

        int sourceSquare = move.SourceSquare();
        int targetSquare = move.TargetSquare();
        int piece = move.Piece();
        int promotedPiece = move.PromotedPiece();

        var newPiece = piece;
        if (promotedPiece != default)
        {
            newPiece = promotedPiece;
        }

        Debug.Assert((uint)sourceSquare < BoardLength);
        Debug.Assert((uint)targetSquare < BoardLength);
        Debug.Assert((uint)piece < PieceBitboardsLength);
        Debug.Assert((uint)newPiece < PieceBitboardsLength);

        PieceBitboards[newPiece].PopBit(targetSquare);
        OccupancyBitboards[side].PopBit(targetSquare);
        Board[targetSquare] = (int)Piece.None;

        // We purposely delay the sets here until after the switch

        switch (move.SpecialMoveFlag())
        {
            case SpecialMoveType.None:
                {
                    var capturedPiece = move.CapturedPiece();

                    if (capturedPiece != (int)Piece.None)
                    {
                        Debug.Assert((uint)capturedPiece < PieceBitboardsLength);

                        PieceBitboards[capturedPiece].SetBit(targetSquare);
                        OccupancyBitboards[oppositeSide].SetBit(targetSquare);
                        Board[targetSquare] = capturedPiece;
                    }

                    break;
                }
            case SpecialMoveType.ShortCastle:
            case SpecialMoveType.LongCastle:
                {
                    var isShortCastle = move.SpecialMoveFlag() == SpecialMoveType.ShortCastle;

                    int rookSourceSquare;
                    if (Configuration.EngineSettings.IsChess960)
                    {
                        // In DFRC castling moves are encoded as KxR, so the target square in the move isn't really the king target square
                        // However, that target square can only be potentially occupied by the castling rook, so all the ops done over it
                        // have already been undone by the rook ops above, or don't matter (removing the king from the target square, where it isn't anyway)

                        // However, the kings needs to be removed from the real target square, providing that's not also its source square
                        // We do it before the rook adjustments, to avoid wrongly emptying rook squares
                        var kingTargetSquare = isShortCastle
                            ? Utils.KingShortCastleSquare(side)
                            : Utils.KingLongCastleSquare(side);

                        // Since we set the king squares after the switch, we don't need the guard here
                        //if (kingTargetSquare != sourceSquare)
                        //{

                        PieceBitboards[newPiece].PopBit(kingTargetSquare);
                        OccupancyBitboards[side].PopBit(kingTargetSquare);
                        Board[kingTargetSquare] = (int)Piece.None;
                        //}

                        rookSourceSquare = targetSquare;
                    }
                    else
                    {
                        rookSourceSquare = isShortCastle
                            ? Utils.ShortCastleRookSourceSquare(side)
                            : Utils.LongCastleRookSourceSquare(side);
                    }

                    var rookTargetSquare = isShortCastle
                        ? Utils.ShortCastleRookTargetSquare(side)
                        : Utils.LongCastleRookTargetSquare(side);
                    var rookIndex = (int)Piece.R + offset;

                    // Popping before setting, because in DFRC they can be the same square
                    PieceBitboards[rookIndex].PopBit(rookTargetSquare);

                    // In DFRC the square where the rook ended could be occupied by the king before castling
                    // Since we set the king squares after the switch, we don't need the guard here
                    //if (rookTargetSquare != InitialKingSquares[side])
                    //{
                    OccupancyBitboards[side].PopBit(rookTargetSquare);
                    Board[rookTargetSquare] = (int)Piece.None;
                    //}

                    PieceBitboards[rookIndex].SetBit(rookSourceSquare);
                    OccupancyBitboards[side].SetBit(rookSourceSquare);
                    Board[rookSourceSquare] = rookIndex;

                    break;
                }
            case SpecialMoveType.EnPassant:
                {
                    Debug.Assert(move.IsEnPassant());

                    var oppositePawnIndex = (int)Piece.p - offset;
                    var capturedPawnSquare = Constants.EnPassantCaptureSquares[targetSquare];

                    Utils.Assert(OccupancyBitboards[(int)Side.Both].GetBit(capturedPawnSquare) == default,
                        $"Expected empty {capturedPawnSquare}");

                    PieceBitboards[oppositePawnIndex].SetBit(capturedPawnSquare);
                    OccupancyBitboards[oppositeSide].SetBit(capturedPawnSquare);
                    Board[capturedPawnSquare] = oppositePawnIndex;

                    break;
                }
        }

        PieceBitboards[piece].SetBit(sourceSquare);
        OccupancyBitboards[side].SetBit(sourceSquare);
        Board[sourceSquare] = piece;

        OccupancyBitboards[2] = OccupancyBitboards[1] | OccupancyBitboards[0];

        // Updating saved values
        _castle = gameState.Castle;
        _enPassant = gameState.EnPassant;

        _uniqueIdentifier = gameState.ZobristKey;
        _kingPawnUniqueIdentifier = gameState.KingPawnKey;
        _minorHash = gameState.MinorKey;
        _majorHash = gameState.MajorKey;
        NonPawnHash[(int)Side.White] = gameState.NonPawnWhiteKey;
        NonPawnHash[(int)Side.Black] = gameState.NonPawnBlackKey;

        IncrementalEvalAccumulator = gameState.IncrementalEvalAccumulator;
        IncrementalPhaseAccumulator = gameState.IncrementalPhaseAccumulator;
        IsIncrementalEval = gameState.IsIncrementalEval;

        Validate();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public NullMoveGameState MakeNullMove()
    {
        var gameState = new NullMoveGameState(this);

        _uniqueIdentifier ^=
            ZobristTable.SideHash()
            ^ ZobristTable.EnPassantHash((int)_enPassant);

        _side = (Side)Utils.OppositeSide((int)_side);
        _enPassant = BoardSquare.noSquare;

        Validate();

        return gameState;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void UnMakeNullMove(NullMoveGameState gameState)
    {
        _side = (Side)Utils.OppositeSide((int)_side);
        _enPassant = gameState.EnPassant;
        _uniqueIdentifier = gameState.ZobristKey;

        Validate();
    }

    /// <summary>
    /// False if any of the kings has been captured, or if the opponent king is in check.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool IsValid()
    {
        var offset = Utils.PieceOffset((int)_side);

        var kingBitboard = PieceBitboards[(int)Piece.K + offset];
        var kingSquare = kingBitboard.Empty() ? -1 : kingBitboard.GetLS1BIndex();

        var oppositeKingBitboard = PieceBitboards[(int)Piece.k - offset];
        var oppositeKingSquare = oppositeKingBitboard.Empty() ? -1 : oppositeKingBitboard.GetLS1BIndex();

        return kingSquare >= 0 && oppositeKingSquare >= 0
            && !IsSquareAttacked(oppositeKingSquare, _side);
    }

    /// <summary>
    /// Lightweight version of <see cref="IsValid"/>
    /// False if the opponent king is in check.
    /// This method is meant to be invoked only after a pseudolegal <see cref="MakeMove(int)"/>.
    /// i.e. it doesn't ensure that both kings are on the board
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool WasProduceByAValidMove()
    {
        Debug.Assert(PieceBitboards[(int)Piece.k - Utils.PieceOffset((int)_side)].CountBits() == 1);

        var oppositeKingSquare = PieceBitboards[(int)Piece.k - Utils.PieceOffset((int)_side)].GetLS1BIndex();

#if DEBUG
        var isValid = !IsSquareAttacked(oppositeKingSquare, _side);

        if (isValid)
        {
            Validate();
        }

        return isValid;
#else
        return !IsSquareAttacked(oppositeKingSquare, _side);
#endif
    }

    #endregion

    #region Attacks

    /// <summary>
    /// Overload that has rooks and bishops precalculated for the position
    /// </summary>
    /// <param name="rooks">Includes Queen bitboard</param>
    /// <param name="bishops">Includes Queen bitboard</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong AllAttackersTo(int square, Bitboard occupancy, Bitboard rooks, Bitboard bishops)
    {
        Debug.Assert(square != (int)BoardSquare.noSquare);

        return (rooks & Attacks.RookAttacks(square, occupancy))
            | (bishops & Attacks.BishopAttacks(square, occupancy))
            | (PieceBitboards[(int)Piece.p] & Attacks.PawnAttacks((int)Side.White, square))
            | (PieceBitboards[(int)Piece.P] & Attacks.PawnAttacks((int)Side.Black, square))
            | (Knights & Attacks.KnightAttacks[square])
            | (Kings & Attacks.KingAttacks[square]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong AllAttackersTo(int square)
    {
        Debug.Assert(square != (int)BoardSquare.noSquare);

        var occupancy = OccupancyBitboards[(int)Side.Both];
        var queens = Queens;
        var rooks = queens | Rooks;
        var bishops = queens | Bishops;

        return (rooks & Attacks.RookAttacks(square, occupancy))
            | (bishops & Attacks.BishopAttacks(square, occupancy))
            | (PieceBitboards[(int)Piece.p] & Attacks.PawnAttacks((int)Side.White, square))
            | (PieceBitboards[(int)Piece.P] & Attacks.PawnAttacks((int)Side.Black, square))
            | (Knights & Attacks.KnightAttacks[square])
            | (Kings & Attacks.KingAttacks[square]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong AllSideAttackersTo(int square, int side)
    {
        Debug.Assert(square != (int)BoardSquare.noSquare);
        Debug.Assert(side != (int)Side.Both);

        var offset = Utils.PieceOffset(side);

        var occupancy = OccupancyBitboards[(int)Side.Both];

        var queens = PieceBitboards[(int)Piece.q - offset];
        var rooks = queens | PieceBitboards[(int)Piece.r - offset];
        var bishops = queens | PieceBitboards[(int)Piece.b - offset];

        return (rooks & Attacks.RookAttacks(square, occupancy))
            | (bishops & Attacks.BishopAttacks(square, occupancy))
            | (PieceBitboards[(int)Piece.p - offset] & Attacks.PawnAttacks(side, square))
            | (PieceBitboards[(int)Piece.n - offset] & Attacks.KnightAttacks[square]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsSquareAttacked(int squareIndex, Side sideToMove)
    {
        Debug.Assert(sideToMove != Side.Both);

        var sideToMoveInt = (int)sideToMove;
        var offset = Utils.PieceOffset(sideToMoveInt);
        var bothSidesOccupancy = OccupancyBitboards[(int)Side.Both];

        // I tried to order them from most to least likely - not tested
        return
            IsSquareAttackedByPawns(squareIndex, sideToMoveInt, offset)
            || IsSquareAttackedByKing(squareIndex, offset)
            || IsSquareAttackedByKnights(squareIndex, offset)
            || IsSquareAttackedByBishops(squareIndex, offset, bothSidesOccupancy, out var bishopAttacks)
            || IsSquareAttackedByRooks(squareIndex, offset, bothSidesOccupancy, out var rookAttacks)
            || IsSquareAttackedByQueens(offset, bishopAttacks, rookAttacks);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool AreSquaresAttacked(ulong squaresBitboard, Side attackingSide, Bitboard attacks)
    {
        if (attacks.NotEmpty())
        {
            return (attacks & squaresBitboard).NotEmpty();
        }

        // Fallback: no threats
        while (squaresBitboard.NotEmpty())
        {
            squaresBitboard = squaresBitboard.WithoutLS1B(out var square);

            if (IsSquareAttacked(square, attackingSide))
            {
                return true;
            }
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool IsInCheck()
    {
        var oppositeSideInt = Utils.OppositeSide((int)_side);
        var oppositeSideOffset = Utils.PieceOffset(oppositeSideInt);

        var kingSquare = PieceBitboards[(int)Piece.k - oppositeSideOffset].GetLS1BIndex();

        var bothSidesOccupancy = OccupancyBitboards[(int)Side.Both];

        // I tried to order them from most to least likely - not tested
        return
            IsSquareAttackedByRooks(kingSquare, oppositeSideOffset, bothSidesOccupancy, out var rookAttacks)
            || IsSquareAttackedByBishops(kingSquare, oppositeSideOffset, bothSidesOccupancy, out var bishopAttacks)
            || IsSquareAttackedByQueens(oppositeSideOffset, bishopAttacks, rookAttacks)
            || IsSquareAttackedByKnights(kingSquare, oppositeSideOffset)
            || IsSquareAttackedByPawns(kingSquare, oppositeSideInt, oppositeSideOffset);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsSquareAttackedByPawns(int squareIndex, int sideToMove, int offset)
    {
        var oppositeColorIndex = sideToMove ^ 1;

        return (Attacks.PawnAttacks(oppositeColorIndex, squareIndex) & PieceBitboards[offset]).NotEmpty();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsSquareAttackedByKnights(int squareIndex, int offset)
    {
        Debug.Assert((uint)squareIndex < BoardLength);

        return (Attacks.KnightAttacks[squareIndex] & PieceBitboards[(int)Piece.N + offset]).NotEmpty();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsSquareAttackedByKing(int squareIndex, int offset)
    {
        Debug.Assert((uint)squareIndex < BoardLength);

        return (Attacks.KingAttacks[squareIndex] & PieceBitboards[(int)Piece.K + offset]).NotEmpty();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsSquareAttackedByBishops(int squareIndex, int offset, Bitboard bothSidesOccupancy, out Bitboard bishopAttacks)
    {
        bishopAttacks = Attacks.BishopAttacks(squareIndex, bothSidesOccupancy);
        return (bishopAttacks & PieceBitboards[(int)Piece.B + offset]).NotEmpty();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsSquareAttackedByRooks(int squareIndex, int offset, Bitboard bothSidesOccupancy, out Bitboard rookAttacks)
    {
        rookAttacks = Attacks.RookAttacks(squareIndex, bothSidesOccupancy);
        return (rookAttacks & PieceBitboards[(int)Piece.R + offset]).NotEmpty();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsSquareAttackedByQueens(int offset, Bitboard bishopAttacks, Bitboard rookAttacks)
    {
        var queenAttacks = Attacks.QueenAttacks(rookAttacks, bishopAttacks);
        return (queenAttacks & PieceBitboards[(int)Piece.Q + offset]).NotEmpty();
    }

    #endregion

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong MaterialHash()
    {
        ulong hash = 0;

        var pieces = PieceBitboards;

#pragma warning disable CS0675 // Bitwise-or operator used on a sign-extended operand - CountBits always returns a positive value
        hash |= (ulong)pieces[(int)Piece.P].CountBits();
        hash |= (ulong)pieces[(int)Piece.N].CountBits() << 6;
        hash |= (ulong)pieces[(int)Piece.B].CountBits() << 12;
        hash |= (ulong)pieces[(int)Piece.R].CountBits() << 18;
        hash |= (ulong)pieces[(int)Piece.Q].CountBits() << 24;

        hash |= (ulong)pieces[(int)Piece.p].CountBits() << 30;
        hash |= (ulong)pieces[(int)Piece.n].CountBits() << 36;
        hash |= (ulong)pieces[(int)Piece.b].CountBits() << 42;
        hash |= (ulong)pieces[(int)Piece.r].CountBits() << 48;
        hash |= (ulong)pieces[(int)Piece.q].CountBits() << 54;
#pragma warning restore CS0675 // Bitwise-or operator used on a sign-extended operand

        return Utils.Murmur3(hash);
    }

    public int CountPieces() => OccupancyBitboards[(int)Side.Both].CountBits();

    public string FEN(int halfMovesWithoutCaptureOrPawnMove = 0, int fullMoveClock = 1)
    {
        var sb = ObjectPools.StringBuilderPool.Get();
        sb.EnsureCapacity(100);

        for (var rank = 0; rank < 8; ++rank)
        {
            int emptyCount = 0;

            for (var file = 0; file < 8; ++file)
            {
                var square = (rank * 8) + file;
                var foundPiece = Board[square];

                if (foundPiece == (int)Piece.None)
                {
                    ++emptyCount;
                    continue;
                }

                if (emptyCount != 0)
                {
                    sb.Append((char)('0' + emptyCount));
                    emptyCount = 0;
                }

                sb.Append(Constants.AsciiPieces[foundPiece]);
            }

            if (emptyCount != 0)
            {
                sb.Append((char)('0' + emptyCount));
            }

            if (rank != 7)
            {
                sb.Append('/');
            }
        }

        sb.Append(' ');
        sb.Append(_side == Side.White ? 'w' : 'b');

        sb.Append(' ');
        var lengthBeforeCastlingRights = sb.Length;

        if (!Configuration.EngineSettings.IsChess960)
        {
            if ((_castle & (int)CastlingRights.WK) != default)
            {
                sb.Append('K');
            }
            if ((_castle & (int)CastlingRights.WQ) != default)
            {
                sb.Append('Q');
            }
            if ((_castle & (int)CastlingRights.BK) != default)
            {
                sb.Append('k');
            }
            if ((_castle & (int)CastlingRights.BQ) != default)
            {
                sb.Append('q');
            }
        }
        else
        {
            // Shredder-FEN style (always showing columns), no support for X-FEN style yet (showing KQkq when not-ambiguous)
            if ((_castle & (int)CastlingRights.WK) != default)
            {
                char file = (char)('A' + Constants.File(WhiteShortCastle.TargetSquare()));
                sb.Append(file);
            }
            if ((_castle & (int)CastlingRights.WQ) != default)
            {
                char file = (char)('A' + Constants.File(WhiteLongCastle.TargetSquare()));
                sb.Append(file);
            }
            if ((_castle & (int)CastlingRights.BK) != default)
            {
                char file = (char)('a' + Constants.File(BlackShortCastle.TargetSquare()));
                sb.Append(file);
            }
            if ((_castle & (int)CastlingRights.BQ) != default)
            {
                char file = (char)('a' + Constants.File(BlackLongCastle.TargetSquare()));
                sb.Append(file);
            }
        }

        if (sb.Length == lengthBeforeCastlingRights)
        {
            sb.Append('-');
        }

        sb.Append(' ');

        sb.Append(
            (_enPassant == BoardSquare.noSquare
                || (Attacks.PawnAttacks(Utils.OppositeSide((int)_side), (int)_enPassant)
                    & PieceBitboards[(int)Piece.P + Utils.PieceOffset((int)_side)]) == 0)
            ? "-"
            : Constants.Coordinates[(int)_enPassant]);

        sb.Append(' ')
          .Append(halfMovesWithoutCaptureOrPawnMove)
          .Append(' ')
          .Append(fullMoveClock);

        var result = sb.ToString();

        ObjectPools.StringBuilderPool.Return(sb);

        return result;
    }

#pragma warning disable S106, S2228 // Standard outputs should not be used directly to log anything

    /// <summary>
    /// Combines <see cref="PieceBitboards"/>, <see cref="_side"/>, <see cref="_castle"/> and <see cref="_enPassant"/>
    /// into a human-friendly representation
    /// </summary>
    public void Print(int halfMovesWithoutCaptureOrPawnMove = -1, int fullMoves = 1)
    {
        const string separator = "____________________________________________________";
        Console.WriteLine(separator + Environment.NewLine);

        for (var rank = 0; rank < 8; ++rank)
        {
            for (var file = 0; file < 8; ++file)
            {
                if (file == 0)
                {
                    Console.Write($"{8 - rank}  ");
                }

                var squareIndex = BitboardExtensions.SquareIndex(rank, file);

                var piece = -1;

                for (int bbIndex = 0; bbIndex < PieceBitboardsLength; ++bbIndex)
                {
                    if (PieceBitboards[bbIndex].GetBit(squareIndex))
                    {
                        piece = bbIndex;
                        break;
                    }
                }

                var pieceRepresentation = piece == -1
                    ? '.'
                    : Constants.AsciiPieces[piece];

                Console.Write($" {pieceRepresentation}");
            }

            Console.WriteLine();
        }

        Console.Write("\n    a b c d e f g h\n");

#pragma warning disable RCS1214 // Unnecessary interpolated string.
        Console.WriteLine();
        Console.WriteLine($"    Side:\t{_side}");
        Console.WriteLine($"    Enpassant:\t{(_enPassant == BoardSquare.noSquare ? "no" : Constants.Coordinates[(int)_enPassant])}");

        if (!Configuration.EngineSettings.IsChess960)
        {
            Console.WriteLine($"    Castling:\t" +
                $"{((_castle & (int)CastlingRights.WK) != default ? 'K' : '-')}" +
                $"{((_castle & (int)CastlingRights.WQ) != default ? 'Q' : '-')} | " +
                $"{((_castle & (int)CastlingRights.BK) != default ? 'k' : '-')}" +
                $"{((_castle & (int)CastlingRights.BQ) != default ? 'q' : '-')}");
        }
        else
        {
            char whiteKingSide = '-', whiteQueenside = '-', blackKingside = '-', blackQueenside = '-';

            if ((_castle & (int)CastlingRights.WK) != default)
            {
                whiteKingSide = (char)('A' + Constants.File(WhiteShortCastle.TargetSquare()));
            }
            if ((_castle & (int)CastlingRights.WQ) != default)
            {
                whiteQueenside = (char)('A' + Constants.File(WhiteLongCastle.TargetSquare()));
            }
            if ((_castle & (int)CastlingRights.BK) != default)
            {
                blackKingside = (char)('a' + Constants.File(BlackShortCastle.TargetSquare()));
            }
            if ((_castle & (int)CastlingRights.BQ) != default)
            {
                blackQueenside = (char)('a' + Constants.File(BlackLongCastle.TargetSquare()));
            }

            Console.WriteLine($"    Castling:\t" +
                whiteKingSide +
                $"{whiteQueenside} | " +
                blackKingside +
                $"{blackQueenside}");
        }

        if (halfMovesWithoutCaptureOrPawnMove != -1)
        {
            Console.WriteLine($"    Half-moves:\t{halfMovesWithoutCaptureOrPawnMove}");
        }

        Console.WriteLine($"    FEN:\t{FEN(halfMovesWithoutCaptureOrPawnMove, fullMoves)}");
#pragma warning restore RCS1214 // Unnecessary interpolated string.

        Console.WriteLine(separator);
    }

    [Conditional("DEBUG")]
    public void PrintAttackedSquares(Side sideToMove)
    {
        const string separator = "____________________________________________________";
        Console.WriteLine(separator);

        for (var rank = 0; rank < 8; ++rank)
        {
            for (var file = 0; file < 8; ++file)
            {
                if (file == 0)
                {
                    Console.Write($"{8 - rank}  ");
                }

                var squareIndex = BitboardExtensions.SquareIndex(rank, file);

                var pieceRepresentation = IsSquareAttacked(squareIndex, sideToMove)
                    ? '1'
                    : '.';

                Console.Write($" {pieceRepresentation}");
            }

            Console.WriteLine();
        }

        Console.Write("\n    a b c d e f g h\n");
        Console.WriteLine(separator);
    }

#pragma warning restore S106, S2228 // Standard outputs should not be used directly to log anything

    /// <summary>
    /// Inspired by rawr's validation method
    /// </summary>
    [Conditional("DEBUG")]
    public void Validate()
    {
        const string failureMessage = "Position validation failed";

        Debug.Assert(_side != Side.Both, failureMessage, "Side == Side.Both");

        var whitePawns = PieceBitboards[(int)Piece.P];
        var blackPawns = PieceBitboards[(int)Piece.p];
        var whiteKnights = PieceBitboards[(int)Piece.N];
        var whiteBishops = PieceBitboards[(int)Piece.B];
        var whiteRooks = PieceBitboards[(int)Piece.R];
        var whiteQueens = PieceBitboards[(int)Piece.Q];
        var whiteKings = PieceBitboards[(int)Piece.K];
        var blackKnights = PieceBitboards[(int)Piece.n];
        var blackBishops = PieceBitboards[(int)Piece.b];
        var blackRooks = PieceBitboards[(int)Piece.r];
        var blackQueens = PieceBitboards[(int)Piece.q];
        var blackKings = PieceBitboards[(int)Piece.k];

        // No pawns in 1 and 8 ranks
        Debug.Assert((whitePawns & Constants.PawnSquares) == whitePawns, failureMessage, "White pawn(s) un 1-8");
        Debug.Assert((blackPawns & Constants.PawnSquares) == blackPawns, failureMessage, "Black pawn(s) un 1-8");

        // No side occupancy overlap
        Debug.Assert((OccupancyBitboards[(int)Side.White] & OccupancyBitboards[(int)Side.Black]).Empty(), failureMessage, "White and Black overlap");

        // Side.Both occupancy overlap
        Debug.Assert((OccupancyBitboards[(int)Side.White] | OccupancyBitboards[(int)Side.Black]) == OccupancyBitboards[(int)Side.Both], failureMessage, "Occupancy not correct");

        // No piece overlap
        const string pieceOverlapMessage = "Piece overlap";
        // Pawns
        Debug.Assert((whitePawns & whiteKnights).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whitePawns & whiteBishops).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whitePawns & whiteRooks).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whitePawns & whiteQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whitePawns & whiteKings).Empty(), failureMessage, pieceOverlapMessage);

        Debug.Assert((whitePawns & blackPawns).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whitePawns & blackKnights).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whitePawns & blackBishops).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whitePawns & blackRooks).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whitePawns & blackQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whitePawns & blackKings).Empty(), failureMessage, pieceOverlapMessage);

        Debug.Assert((blackPawns & blackKnights).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((blackPawns & blackBishops).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((blackPawns & blackRooks).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((blackPawns & blackQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((blackPawns & blackKings).Empty(), failureMessage, pieceOverlapMessage);

        // Knights
        Debug.Assert((whiteKnights & whiteBishops).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKnights & whiteRooks).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKnights & whiteQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKnights & whiteKings).Empty(), failureMessage, pieceOverlapMessage);

        Debug.Assert((whiteKnights & blackPawns).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKnights & blackKnights).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKnights & blackBishops).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKnights & blackRooks).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKnights & blackQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKnights & blackKings).Empty(), failureMessage, pieceOverlapMessage);

        Debug.Assert((blackKnights & blackBishops).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((blackKnights & blackRooks).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((blackKnights & blackQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((blackKnights & blackKings).Empty(), failureMessage, pieceOverlapMessage);

        // Bishops
        Debug.Assert((whiteBishops & whiteRooks).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteBishops & whiteQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteBishops & whiteKings).Empty(), failureMessage, pieceOverlapMessage);

        Debug.Assert((whiteBishops & blackPawns).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteBishops & blackKnights).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteBishops & blackBishops).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteBishops & blackRooks).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteBishops & blackQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteBishops & blackKings).Empty(), failureMessage, pieceOverlapMessage);

        Debug.Assert((blackBishops & blackRooks).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((blackBishops & blackQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((blackBishops & blackKings).Empty(), failureMessage, pieceOverlapMessage);

        // Rooks
        Debug.Assert((whiteRooks & whiteQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteRooks & whiteKings).Empty(), failureMessage, pieceOverlapMessage);

        Debug.Assert((whiteRooks & blackPawns).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteRooks & blackKnights).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteRooks & blackBishops).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteRooks & blackRooks).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteRooks & blackQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteRooks & blackKings).Empty(), failureMessage, pieceOverlapMessage);

        Debug.Assert((blackRooks & blackQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((blackRooks & blackKings).Empty(), failureMessage, pieceOverlapMessage);

        // Queens
        Debug.Assert((whiteQueens & whiteKings).Empty(), failureMessage, pieceOverlapMessage);

        Debug.Assert((whiteQueens & blackPawns).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteQueens & blackKnights).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteQueens & blackBishops).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteQueens & blackRooks).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteQueens & blackQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteQueens & blackKings).Empty(), failureMessage, pieceOverlapMessage);

        Debug.Assert((blackQueens & blackKings).Empty(), failureMessage, pieceOverlapMessage);

        // Kings
        Debug.Assert((whiteKings & blackPawns).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKings & blackKnights).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKings & blackBishops).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKings & blackRooks).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKings & blackQueens).Empty(), failureMessage, pieceOverlapMessage);
        Debug.Assert((whiteKings & blackKings).Empty(), failureMessage, pieceOverlapMessage);

        // 1 king per side
        Debug.Assert(whiteKings.CountBits() == 1, failureMessage, $"More than one white king, or none: {whiteKings}");
        Debug.Assert(blackKings.CountBits() == 1, failureMessage, $"More than one black king, or none: {blackKings}");

#if DEBUG
        if (_castle != 0)
        {
            var whiteKingSourceSquare = _initialKingSquares[(int)Side.White];

            // Castling rights and king/rook positions
            if ((_castle & (int)CastlingRights.WK) != 0)
            {
                Debug.Assert(whiteKings.GetBit(whiteKingSourceSquare), failureMessage, "No white king on e1 when short castling rights");

                Debug.Assert(_initialKingsideRookSquares[(int)Side.White] != CastlingData.DefaultValues, failureMessage, "White initial kingside rook not set");
                Debug.Assert(whiteRooks.GetBit(_initialKingsideRookSquares[(int)Side.White]), failureMessage, $"No white rook on {(BoardSquare)_initialKingsideRookSquares[(int)Side.White]} when short castling rights");
            }

            if ((_castle & (int)CastlingRights.WQ) != 0)
            {
                Debug.Assert(whiteKings.GetBit(whiteKingSourceSquare), failureMessage, "No white king on e1 when long castling rights");

                Debug.Assert(whiteRooks.GetBit(_initialQueensideRookSquares[(int)Side.White]), failureMessage, $"No white rook on {(BoardSquare)_initialQueensideRookSquares[(int)Side.White]} when long castling rights");
                Debug.Assert(_initialQueensideRookSquares[(int)Side.White] != CastlingData.DefaultValues, failureMessage, "White initial queenside rook not set");
            }

            var blackKingSourceSquare = _initialKingSquares[(int)Side.Black];

            if ((_castle & (int)CastlingRights.BK) != 0)
            {
                Debug.Assert(blackKings.GetBit(blackKingSourceSquare), failureMessage, "No black king on e8 when short castling rights");

                Debug.Assert(_initialKingsideRookSquares[(int)Side.Black] != CastlingData.DefaultValues, failureMessage, "Black initial kingside rook not set");
                Debug.Assert(blackRooks.GetBit(_initialKingsideRookSquares[(int)Side.Black]), failureMessage, $"No black rook on {(BoardSquare)_initialKingsideRookSquares[(int)Side.Black]} when short castling rights");
            }

            if ((_castle & (int)CastlingRights.BQ) != 0)
            {
                Debug.Assert(blackKings.GetBit(blackKingSourceSquare), failureMessage, "No black king on e8 when long castling rights");

                Debug.Assert(blackRooks.GetBit(_initialQueensideRookSquares[(int)Side.Black]), failureMessage, $"No black rook on {(BoardSquare)_initialQueensideRookSquares[(int)Side.Black]} when long castling rights");
                Debug.Assert(_initialQueensideRookSquares[(int)Side.Black] != CastlingData.DefaultValues, failureMessage, "Black initial queenside rook not set");
            }
        }
#endif

        // En-passant and pawn to be captured position
        if (_enPassant != BoardSquare.noSquare)
        {
            Debug.Assert(!OccupancyBitboards[(int)Side.Both].GetBit((int)_enPassant), failureMessage, $"Non-empty en passant square {_enPassant}");

            var rank = Constants.Rank((int)_enPassant);
            Debug.Assert(rank == 2 || rank == 5, failureMessage, $"Wrong en-passant rank for {_enPassant}");

            var pawnToCaptureSquare = Constants.EnPassantCaptureSquares[(int)_enPassant];

            if (_side == Side.White)
            {
                Debug.Assert(blackPawns.GetBit(pawnToCaptureSquare), failureMessage, $"No black pawn on en-passant capture square for {_enPassant}");
            }
            else
            {
                Debug.Assert(whitePawns.GetBit(pawnToCaptureSquare), failureMessage, $"No white pawn on en-passant capture square for {_enPassant}");
            }
        }

        // Can't capture opponent's king
        Debug.Assert(!IsSquareAttacked(PieceBitboards[(int)Piece.k - Utils.PieceOffset((int)_side)].GetLS1BIndex(), _side), failureMessage, "Can't capture opponent's king");

        Debug.Assert(Math.Min(MaxPhase, PhaseFromScratch()) == Phase(), failureMessage, $"Wrong incremental phase: {Phase()} vs from scratch {Math.Min(MaxPhase, PhaseFromScratch())}");
    }

    [Conditional("DEBUG")]
    private void AssertAttackPopulation(ref EvaluationContext evaluationContext)
    {
        var attacks = evaluationContext.Attacks;

        Debug.Assert(PieceBitboards[(int)Piece.P].Empty() || attacks[(int)Piece.P].NotEmpty());
        Debug.Assert(PieceBitboards[(int)Piece.N].Empty() || attacks[(int)Piece.N].NotEmpty());
        Debug.Assert(PieceBitboards[(int)Piece.B].Empty() || attacks[(int)Piece.B].NotEmpty());
        Debug.Assert(PieceBitboards[(int)Piece.R].Empty() || attacks[(int)Piece.R].NotEmpty());
        Debug.Assert(PieceBitboards[(int)Piece.Q].Empty() || attacks[(int)Piece.Q].NotEmpty());
        Debug.Assert(attacks[(int)Piece.K].NotEmpty());
        Debug.Assert(evaluationContext.AttacksBySide[(int)Side.White].NotEmpty());

        Debug.Assert(PieceBitboards[(int)Piece.p].Empty() || attacks[(int)Piece.p].NotEmpty());
        Debug.Assert(PieceBitboards[(int)Piece.n].Empty() || attacks[(int)Piece.n].NotEmpty());
        Debug.Assert(PieceBitboards[(int)Piece.b].Empty() || attacks[(int)Piece.b].NotEmpty());
        Debug.Assert(PieceBitboards[(int)Piece.r].Empty() || attacks[(int)Piece.r].NotEmpty());
        Debug.Assert(PieceBitboards[(int)Piece.q].Empty() || attacks[(int)Piece.q].NotEmpty());
        Debug.Assert(attacks[(int)Piece.k].NotEmpty());
        Debug.Assert(evaluationContext.AttacksBySide[(int)Side.Black].NotEmpty());
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposedValue)
        {
            if (disposing)
            {
#if DEBUG
                ArrayPool<int>.Shared.Return(_initialKingSquares);
                ArrayPool<int>.Shared.Return(_initialKingsideRookSquares);
                ArrayPool<int>.Shared.Return(_initialQueensideRookSquares);
#endif

            }
            _disposedValue = true;
        }
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}
