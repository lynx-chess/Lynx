using Lynx.Model;
using System.Diagnostics;
using System.Runtime.CompilerServices;

using static Lynx.PinnedArrays;

namespace Lynx;

/// <summary>
/// White pawns in file 1 are used to encode en-passant pawns
/// Black pawns in file 8 are used to encode castling rights and side
/// </summary>
public static unsafe class ZobristTable
{
    private const int RandomSeed = int.MaxValue;

    private const int CastleHashesLength = 16;

    /// <summary>
    /// [64 x 12], index: (square x 12) + piece
    /// </summary>
    private static readonly ulong* _pieceTable;

    private static readonly ulong* _50mrTable;

    private static readonly int _50mrTableLength;

    private static readonly ulong* _castleHashes;

#pragma warning disable CA1810 // Initialize reference type static fields inline

    static ZobristTable()
    {
        var random = new LynxRandom(RandomSeed);

        _pieceTable = CopyToPinnedArray(InitializeZobristTable(random));

        _50mrTableLength = Constants.HalfMovesCounterLength;
        _50mrTable = AllocatePinnedArray(_50mrTableLength, out Span<ulong> fiftyMovesRuleTable);
        Initialize50mrTable(fiftyMovesRuleTable, random);

        _castleHashes = AllocatePinnedArray(CastleHashesLength, out Span<ulong> castleHashes);

        ulong WK_Hash = PieceHash((int)BoardSquare.a8, (int)Piece.p);
        ulong WQ_Hash = PieceHash((int)BoardSquare.b8, (int)Piece.p);
        ulong BK_Hash = PieceHash((int)BoardSquare.c8, (int)Piece.p);
        ulong BQ_Hash = PieceHash((int)BoardSquare.d8, (int)Piece.p);

        castleHashes[(int)CastlingRights.None] = 0;

        castleHashes[(int)CastlingRights.WK] = WK_Hash;
        castleHashes[(int)CastlingRights.WQ] = WQ_Hash;
        castleHashes[(int)CastlingRights.BK] = BK_Hash;
        castleHashes[(int)CastlingRights.BQ] = BQ_Hash;

        castleHashes[(int)(CastlingRights.WK | CastlingRights.WQ)] = WK_Hash ^ WQ_Hash;
        castleHashes[(int)(CastlingRights.WK | CastlingRights.BK)] = WK_Hash ^ BK_Hash;
        castleHashes[(int)(CastlingRights.WK | CastlingRights.BQ)] = WK_Hash ^ BQ_Hash;
        castleHashes[(int)(CastlingRights.WQ | CastlingRights.BK)] = WQ_Hash ^ BK_Hash;
        castleHashes[(int)(CastlingRights.WQ | CastlingRights.BQ)] = WQ_Hash ^ BQ_Hash;
        castleHashes[(int)(CastlingRights.BK | CastlingRights.BQ)] = BK_Hash ^ BQ_Hash;

        castleHashes[(int)(CastlingRights.WK | CastlingRights.WQ | CastlingRights.BK)] = WK_Hash ^ WQ_Hash ^ BK_Hash;
        castleHashes[(int)(CastlingRights.WK | CastlingRights.WQ | CastlingRights.BQ)] = WK_Hash ^ WQ_Hash ^ BQ_Hash;
        castleHashes[(int)(CastlingRights.WK | CastlingRights.BK | CastlingRights.BQ)] = WK_Hash ^ BK_Hash ^ BQ_Hash;
        castleHashes[(int)(CastlingRights.WQ | CastlingRights.BK | CastlingRights.BQ)] = WQ_Hash ^ BK_Hash ^ BQ_Hash;

        castleHashes[(int)(CastlingRights.WK | CastlingRights.WQ | CastlingRights.BK | CastlingRights.BQ)] = WK_Hash ^ WQ_Hash ^ BK_Hash ^ BQ_Hash;
    }

#pragma warning restore CA1810 // Initialize reference type static fields inline

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong HalfMovesWithoutCaptureOrPawnMoveHash(int counter)
    {
        Debug.Assert((uint)counter < Constants.HalfMovesCounterLength);

        return _50mrTable[counter];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong PieceHash(int boardSquare, int piece)
    {
        Debug.Assert((uint)boardSquare < 64);
        Debug.Assert((uint)piece < 12);

        return _pieceTable[(boardSquare * 12) + piece];
    }

    /// <summary>
    /// Uses <see cref="Piece.P"/> and squares <see cref="BoardSquare.a1"/>-<see cref="BoardSquare.h1"/>
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong EnPassantHash(int enPassantSquare)
    {
        if (enPassantSquare == (int)BoardSquare.noSquare)
        {
            return default;
        }

        Debug.Assert(Constants.EnPassantCaptureSquares.Length > enPassantSquare && Constants.EnPassantCaptureSquares[enPassantSquare] != 0,
            $"{Constants.Coordinates[enPassantSquare]} is not a valid en-passant square");

        var file = enPassantSquare & 0x07;  // enPassantSquare % 8

        return PieceHash(file, (int)Piece.P);
    }

    /// <summary>
    /// Uses <see cref="Piece.p"/> and <see cref="BoardSquare.h8"/>
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong SideHash()
    {
        return PieceHash((int)BoardSquare.h8, (int)Piece.p);
    }

    /// <summary>
    /// Uses <see cref="Piece.p"/> and <see cref="BoardSquare.h8"/>.
    /// Differentiates white and black sides
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong SideHash(ulong side)
    {
        return side * PieceHash((int)BoardSquare.h8, (int)Piece.p);
    }

    /// <summary>
    /// Uses <see cref="Piece.p"/> and
    /// <see cref="BoardSquare.a8"/> for <see cref="CastlingRights.WK"/>, <see cref="BoardSquare.b8"/> for <see cref="CastlingRights.WQ"/>
    /// <see cref="BoardSquare.c8"/> for <see cref="CastlingRights.BK"/>, <see cref="BoardSquare.d8"/> for <see cref="CastlingRights.BQ"/>
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong CastleHash(byte castle)
    {
        Debug.Assert(castle < CastleHashesLength, $"Castle value {castle} is out of bounds for the castle hash table");

        return _castleHashes[castle];
    }

    /// <summary>
    /// Calculates from scratch the hash of a position
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong PositionHash(Position position)
    {
        ulong positionHash = 0;

        for (int pieceIndex = 0; pieceIndex < 12; ++pieceIndex)
        {
            var bitboard = position.PieceBitboards[pieceIndex];

            while (bitboard.NotEmpty())
            {
                bitboard = bitboard.WithoutLS1B(out var pieceSquareIndex);

                positionHash ^= PieceHash(pieceSquareIndex, pieceIndex);
            }
        }

        positionHash ^= EnPassantHash((int)position.EnPassant)
            ^ SideHash((ulong)position.Side)
            ^ CastleHash(position.Castle);

        return positionHash;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong PositionHash(Position position, ulong kingPawnHash, ulong nonPawnWhiteHash, ulong nonPawnBlackHash)
    {
        return kingPawnHash
            ^ nonPawnWhiteHash
            ^ nonPawnBlackHash
            ^ PieceHash(position.WhiteKingSquare, (int)Piece.K)     // Removing king hashes, since they're included in both kingPawn and nonPawn ones
            ^ PieceHash(position.BlackKingSquare, (int)Piece.k)
            ^ EnPassantHash((int)position.EnPassant)
            ^ SideHash((ulong)position.Side)
            ^ CastleHash(position.Castle);
    }

    /// <summary>
    /// Calculates from scratch the pawn structure hash of a position
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong KingPawnHash(Position position)
    {
        ulong pawnKingHash = 0;

        var whitePawns = position.PieceBitboards[(int)Piece.P];
        while (whitePawns.NotEmpty())
        {
            whitePawns = whitePawns.WithoutLS1B(out var pieceSquareIndex);

            pawnKingHash ^= PieceHash(pieceSquareIndex, (int)Piece.P);
        }

        var blackPawns = position.PieceBitboards[(int)Piece.p];
        while (blackPawns.NotEmpty())
        {
            blackPawns = blackPawns.WithoutLS1B(out var pieceSquareIndex);

            pawnKingHash ^= PieceHash(pieceSquareIndex, (int)Piece.p);
        }

        var whiteKing = position.PieceBitboards[(int)Piece.K].GetLS1BIndex();
        pawnKingHash ^= PieceHash(whiteKing, (int)Piece.K);

        var blackKing = position.PieceBitboards[(int)Piece.k].GetLS1BIndex();
        pawnKingHash ^= PieceHash(blackKing, (int)Piece.k);

        return pawnKingHash;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong NonPawnSideHash(Position position, int side)
    {
        ulong nonPawnSideHash = 0;

        var start = 7 - (6 * side);
        var end = 12 - (6 * side);

        for (int pieceIndex = start; pieceIndex < end; ++pieceIndex)
        {
            var bitboard = position.PieceBitboards[pieceIndex];

            while (bitboard.NotEmpty())
            {
                bitboard = bitboard.WithoutLS1B(out var pieceSquareIndex);

                nonPawnSideHash ^= PieceHash(pieceSquareIndex, pieceIndex);
            }
        }

        return nonPawnSideHash;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong MinorHash(Position position)
    {
        ulong minorHash = 0;

        for (int pieceIndex = (int)Piece.N; pieceIndex <= (int)Piece.B; ++pieceIndex)
        {
            var whiteBitboard = position.PieceBitboards[pieceIndex];
            while (whiteBitboard.NotEmpty())
            {
                whiteBitboard = whiteBitboard.WithoutLS1B(out var pieceSquareIndex);

                minorHash ^= PieceHash(pieceSquareIndex, pieceIndex);
            }

            var blackBitboard = position.PieceBitboards[pieceIndex + 6];
            while (blackBitboard.NotEmpty())
            {
                blackBitboard = blackBitboard.WithoutLS1B(out var pieceSquareIndex);

                minorHash ^= PieceHash(pieceSquareIndex, pieceIndex + 6);
            }
        }

        return minorHash;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong MajorHash(Position position)
    {
        ulong majorHash = 0;

        for (int pieceIndex = (int)Piece.R; pieceIndex <= (int)Piece.Q; ++pieceIndex)
        {
            var whiteBitboard = position.PieceBitboards[pieceIndex];
            while (whiteBitboard.NotEmpty())
            {
                whiteBitboard = whiteBitboard.WithoutLS1B(out var pieceSquareIndex);
                majorHash ^= PieceHash(pieceSquareIndex, pieceIndex);
            }

            var blackBitboard = position.PieceBitboards[pieceIndex + 6];
            while (blackBitboard.NotEmpty())
            {
                blackBitboard = blackBitboard.WithoutLS1B(out var pieceSquareIndex);
                majorHash ^= PieceHash(pieceSquareIndex, pieceIndex + 6);
            }
        }

        return majorHash;
    }

    /// <summary>
    /// Recalculates the 50 moves rule hashes.
    /// Needed after a setoption command that affects any of the related SPSA parameters
    /// </summary>
    internal static void Refresh50mrTable()
    {
        var random = new LynxRandom(RandomSeed);

        // Same values as in the static constructor
        _ = InitializeZobristTable(random);

        Initialize50mrTable(new Span<ulong>(_50mrTable, _50mrTableLength), random);
    }

    /// <summary>
    /// Initializes Zobrist table (long[64 x 12])
    /// </summary>
    internal static ulong[] InitializeZobristTable(LynxRandom random)
    {
        var zobristTable = new ulong[64 * 12];

        for (int squareIndex = 0; squareIndex < 64; ++squareIndex)
        {
            for (int pieceIndex = 0; pieceIndex < 12; ++pieceIndex)
            {
                zobristTable[(squareIndex * 12) + pieceIndex] = random.NextUInt64();
            }
        }

        return zobristTable;
    }

    private static void Initialize50mrTable(Span<ulong> fiftyMovesRuleTable, LynxRandom random)
    {
        var initialMoves = Math.Clamp(Configuration.EngineSettings.TT_50MR_Start, 0, fiftyMovesRuleTable.Length);
        var step = Math.Clamp(Configuration.EngineSettings.TT_50MR_Step, 1, fiftyMovesRuleTable.Length);

        var initialVal = random.NextUInt64();
        for (int i = 0; i < initialMoves; ++i)
        {
            fiftyMovesRuleTable[i] = initialVal;
        }

        for (int i = initialMoves; i < fiftyMovesRuleTable.Length; i += step)
        {
            var val = random.NextUInt64();

            for (int j = i; j < i + step && j < fiftyMovesRuleTable.Length; ++j)
            {
                fiftyMovesRuleTable[j] = val;
            }
        }
    }
}
