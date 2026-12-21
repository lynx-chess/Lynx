using Lynx.Model;
using NUnit.Framework;
using CR = Lynx.Model.CastlingRights;

namespace Lynx.Test;

public class FENParserTest
{
    [Test]
    public void PieceBitboards_InitialPosition()
    {
        // Arrange
        Span<Bitboard> pieceTypeBitboards = stackalloc Bitboard[Position.PieceTypeBitboardsLength];
        Span<Bitboard> colorBitboards = stackalloc Bitboard[Position.ColorBitboardsLength];
        Span<int> board = stackalloc int[Position.BoardLength];

        // Make sure a previous Fen doesn't change anything
        const string previuosFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
        _ = FENParser.ParseFEN(previuosFen, pieceTypeBitboards, colorBitboards, board);

        const string fen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

        // Act
        _ = FENParser.ParseFEN(fen, pieceTypeBitboards, colorBitboards, board);

        // Assert
        var pieceBitboards = ColoredPieceBitboards(pieceTypeBitboards, colorBitboards);

        var whitePawns = pieceBitboards[(int)Piece.P];
        Assert.AreEqual(0b1111_1111UL << (6 * 8), whitePawns);
        var blackPawns = pieceBitboards[(int)Piece.p];
        Assert.AreEqual(0b1111_1111UL << (1 * 8), blackPawns);

        var whiteRooks = pieceBitboards[(int)Piece.R];
        Assert.AreEqual(0b1000_0001UL << (7 * 8), whiteRooks);
        var blackRooks = pieceBitboards[(int)Piece.r];
        Assert.AreEqual(0b1000_0001UL << (0 * 8), blackRooks);

        var whiteKnights = pieceBitboards[(int)Piece.N];
        Assert.AreEqual(0b0100_0010UL << (7 * 8), whiteKnights);
        var blackKnights = pieceBitboards[(int)Piece.n];
        Assert.AreEqual(0b0100_0010UL << (0 * 8), blackKnights);

        var whiteBishops = pieceBitboards[(int)Piece.B];
        Assert.AreEqual(0b0010_0100UL << (7 * 8), whiteBishops);
        var blackBishops = pieceBitboards[(int)Piece.b];
        Assert.AreEqual(0b0010_0100UL << (0 * 8), blackBishops);

        var whiteQueen = pieceBitboards[(int)Piece.Q];
        Assert.AreEqual(0b0000_1000UL << (int)BoardSquare.a1, whiteQueen);
        var blackQueen = pieceBitboards[(int)Piece.q];
        Assert.AreEqual(0b0000_1000UL << (0 * 8), blackQueen);

        var whiteKing = pieceBitboards[(int)Piece.K];
        Assert.AreEqual(0b0001_0000UL << (7 * 8), whiteKing);
        var blackKing = pieceBitboards[(int)Piece.k];
        Assert.AreEqual(0b0001_0000UL << (0 * 8), blackKing);
    }

    [Test]
    public void PieceBitboards()
    {
        // Arrange
        const string fen = Constants.TrickyTestPositionFEN;
        Span<Bitboard> pieceTypeBitboards = stackalloc Bitboard[Position.PieceTypeBitboardsLength];
        Span<Bitboard> colorBitboards = stackalloc Bitboard[Position.ColorBitboardsLength];

        // Act
        _ = FENParser.ParseFEN(fen, pieceTypeBitboards, colorBitboards, stackalloc int[Position.BoardLength]);

        // Assert
        var pieceBitboards = ColoredPieceBitboards(pieceTypeBitboards, colorBitboards);

        Assert.True(pieceBitboards[(int)Piece.p].GetBit((int)BoardSquare.a7));
        Assert.True(pieceBitboards[(int)Piece.p].GetBit((int)BoardSquare.b4));
        Assert.True(pieceBitboards[(int)Piece.p].GetBit((int)BoardSquare.c7));
        Assert.True(pieceBitboards[(int)Piece.p].GetBit((int)BoardSquare.d7));
        Assert.True(pieceBitboards[(int)Piece.p].GetBit((int)BoardSquare.e6));
        Assert.True(pieceBitboards[(int)Piece.p].GetBit((int)BoardSquare.f7));
        Assert.True(pieceBitboards[(int)Piece.p].GetBit((int)BoardSquare.g6));
        Assert.True(pieceBitboards[(int)Piece.p].GetBit((int)BoardSquare.h3));

        Assert.True(pieceBitboards[(int)Piece.r].GetBit(Constants.InitialBlackQueensideRookSquare));
        Assert.True(pieceBitboards[(int)Piece.r].GetBit(Constants.InitialBlackKingsideRookSquare));

        Assert.True(pieceBitboards[(int)Piece.n].GetBit((int)BoardSquare.b6));
        Assert.True(pieceBitboards[(int)Piece.n].GetBit((int)BoardSquare.f6));

        Assert.True(pieceBitboards[(int)Piece.b].GetBit((int)BoardSquare.a6));
        Assert.True(pieceBitboards[(int)Piece.b].GetBit((int)BoardSquare.g7));

        Assert.True(pieceBitboards[(int)Piece.q].GetBit((int)BoardSquare.e7));
        Assert.True(pieceBitboards[(int)Piece.k].GetBit((int)BoardSquare.e8));

        Assert.True(pieceBitboards[(int)Piece.P].GetBit((int)BoardSquare.a2));
        Assert.True(pieceBitboards[(int)Piece.P].GetBit((int)BoardSquare.b2));
        Assert.True(pieceBitboards[(int)Piece.P].GetBit((int)BoardSquare.c2));
        Assert.True(pieceBitboards[(int)Piece.P].GetBit((int)BoardSquare.d5));
        Assert.True(pieceBitboards[(int)Piece.P].GetBit((int)BoardSquare.e4));
        Assert.True(pieceBitboards[(int)Piece.P].GetBit((int)BoardSquare.f2));
        Assert.True(pieceBitboards[(int)Piece.P].GetBit((int)BoardSquare.g2));
        Assert.True(pieceBitboards[(int)Piece.P].GetBit((int)BoardSquare.h2));

        Assert.True(pieceBitboards[(int)Piece.R].GetBit(Constants.InitialWhiteQueensideRookSquare));
        Assert.True(pieceBitboards[(int)Piece.R].GetBit(Constants.InitialWhiteKingsideRookSquare));

        Assert.True(pieceBitboards[(int)Piece.N].GetBit((int)BoardSquare.c3));
        Assert.True(pieceBitboards[(int)Piece.N].GetBit((int)BoardSquare.e5));

        Assert.True(pieceBitboards[(int)Piece.B].GetBit((int)BoardSquare.d2));
        Assert.True(pieceBitboards[(int)Piece.B].GetBit((int)BoardSquare.e2));

        Assert.True(pieceBitboards[(int)Piece.Q].GetBit((int)BoardSquare.f3));
        Assert.True(pieceBitboards[(int)Piece.K].GetBit((int)BoardSquare.e1));
    }

    [TestCase("K1k5/8/8/8/8/8/8/8 w - - 0 1")]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1 ")]
    [TestCase(Constants.TrickyTestPositionFEN)]
    [TestCase(Constants.KillerTestPositionFEN)]
    [TestCase(Constants.CmkTestPositionFEN)]
    public void OccupancyBitboards(string fen)
    {
        // Arrange
        Span<Bitboard> pieceTypeBitboards = stackalloc Bitboard[Position.PieceTypeBitboardsLength];
        Span<Bitboard> colorBitboards = stackalloc Bitboard[Position.ColorBitboardsLength];
        Span<int> board = stackalloc int[Position.BoardLength];

        // Make sure a previous Fen doesn't change anything
        const string previuosFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
        _ = FENParser.ParseFEN(previuosFen, pieceTypeBitboards, colorBitboards, board);

        // Act
        _ = FENParser.ParseFEN(fen, pieceTypeBitboards, colorBitboards, board);

        // Assert
        var position = new Position(fen);
        var pieceBitboards = ColoredPieceBitboards(pieceTypeBitboards, colorBitboards);

        var expectedWhiteOccupancy = 0UL;
        expectedWhiteOccupancy |= pieceBitboards[(int)Piece.P];
        expectedWhiteOccupancy |= pieceBitboards[(int)Piece.N];
        expectedWhiteOccupancy |= pieceBitboards[(int)Piece.B];
        expectedWhiteOccupancy |= pieceBitboards[(int)Piece.R];
        expectedWhiteOccupancy |= pieceBitboards[(int)Piece.Q];
        expectedWhiteOccupancy |= pieceBitboards[(int)Piece.K];

        Assert.AreEqual(expectedWhiteOccupancy, colorBitboards[(int)Side.White]);
        Assert.AreEqual(expectedWhiteOccupancy, position.SideOccupancy((int)Side.White));

        var expectedBlackOccupancy = 0UL;
        expectedBlackOccupancy |= pieceBitboards[(int)Piece.p];
        expectedBlackOccupancy |= pieceBitboards[(int)Piece.n];
        expectedBlackOccupancy |= pieceBitboards[(int)Piece.b];
        expectedBlackOccupancy |= pieceBitboards[(int)Piece.r];
        expectedBlackOccupancy |= pieceBitboards[(int)Piece.q];
        expectedBlackOccupancy |= pieceBitboards[(int)Piece.k];

        Assert.AreEqual(expectedBlackOccupancy, colorBitboards[(int)Side.Black]);
        Assert.AreEqual(expectedBlackOccupancy, position.SideOccupancy((int)Side.Black));

        var expectedCombinedOccupancy = expectedWhiteOccupancy | expectedBlackOccupancy;

        Assert.AreEqual(expectedCombinedOccupancy, position.Occupancy);

        var expectedPieceTypes = 0UL;
        for (int pieceType = 0; pieceType < Position.PieceTypeBitboardsLength; ++pieceType)
        {
            Assert.AreEqual(pieceBitboards[pieceType] | pieceBitboards[pieceType + 6], pieceTypeBitboards[pieceType]);
            expectedPieceTypes |= pieceTypeBitboards[pieceType];
        }

        Assert.AreEqual(expectedCombinedOccupancy, expectedPieceTypes);
    }

    [Test]
    public void BuffersAreClearedBeforeParsing()
    {
        // Arrange
        const string fen = Constants.TrickyTestPositionFEN;

        var expectedPieceTypeBitboards = new Bitboard[Position.PieceTypeBitboardsLength];
        var expectedColorBitboards = new Bitboard[Position.ColorBitboardsLength];
        var expectedBoard = new int[Position.BoardLength];
        _ = FENParser.ParseFEN(fen, expectedPieceTypeBitboards, expectedColorBitboards, expectedBoard);

        var pieceTypeBitboards = new Bitboard[Position.PieceTypeBitboardsLength];
        var colorBitboards = new Bitboard[Position.ColorBitboardsLength];
        var board = new int[Position.BoardLength];
        Array.Fill(pieceTypeBitboards, ulong.MaxValue);
        Array.Fill(colorBitboards, ulong.MaxValue);
        Array.Fill(board, int.MaxValue);

        // Act
        _ = FENParser.ParseFEN(fen, pieceTypeBitboards, colorBitboards, board);

        // Assert
        Assert.AreEqual(expectedPieceTypeBitboards, pieceTypeBitboards);
        Assert.AreEqual(expectedColorBitboards, colorBitboards);
        Assert.AreEqual(expectedBoard, board);
    }

    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", Side.White)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR W KQkq - 0 1", Side.White)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR b KQkq - 0 1", Side.Black)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR B KQkq - 0 1", Side.Black)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR A KQkq - 0 1", Side.Both)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR a KQkq - 0 1", Side.Both)]
    public void SideToMove(string fen, Side expectedSide)
    {
        if (expectedSide != Side.Both)
        {
            Assert.AreEqual(expectedSide, ParseFEN(fen).Side);
        }
        else
        {
            Assert.Throws<LynxException>(() => ParseFEN(fen));
        }
    }

    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", (int)CR.WK | (int)CR.WQ | (int)CR.BK | (int)CR.BQ)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w Qkq - 0 1", (int)CR.WQ | (int)CR.BK | (int)CR.BQ)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w Kkq - 0 1", (int)CR.WK | (int)CR.BK | (int)CR.BQ)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQq - 0 1", (int)CR.WK | (int)CR.WQ | (int)CR.BQ)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQk - 0 1", (int)CR.WK | (int)CR.WQ | (int)CR.BK)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQ - 0 1", (int)CR.WK | (int)CR.WQ)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w kq - 0 1", (int)CR.BK | (int)CR.BQ)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w Qq - 0 1", (int)CR.WQ | (int)CR.BQ)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w Kk - 0 1", (int)CR.WK | (int)CR.BK)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w - - 0 1", 0)]
    [TestCase("r3k3/8/8/8/8/8/8/4K2R w KQkq - 0 1", (int)CR.WK | (int)CR.BQ, Description = "Rights without rook are dropped")]
    [TestCase("4k2r/8/8/8/8/8/8/R4K2 w KQkq - 0 1", (int)CR.BK, Description = "Rights without king on e1/e8 are dropped")]
    [TestCase("4k3/8/8/8/8/8/8/4K3 w K - 0 1", 0, Description = "Rights without rook are dropped")]
    [TestCase("rnkrbbqn/pppp1ppp/8/4p3/4P3/3P4/PPP2PPP/NNQRKRBB b KQkq - 0 1", 0, Description = "X-FEN DFRC position without UCI_Chess960")]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w Z - 0 1", -1)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w WZ - 0 1", -1)]
    public void CastlingRights(string fen, int expectedCastleResult)
    {
        // Arrange
        // Make sure a previous Fen doesn't change anything
        const string previuosFen = "K15k/8/8/8/8/8/8/8 w KQkq - 0 1";
        Assert.DoesNotThrow(() => ParseFEN(previuosFen));

        if (expectedCastleResult >= 0)
        {
            // Act
            var result = ParseFEN(fen);

            //Assert
            Assert.AreEqual(expectedCastleResult, result.Castle);
        }
        else
        {
            // Act and Assert
            Assert.Throws<LynxException>(() => ParseFEN(fen));
        }
    }

    [TestCase("rnbqkbnr/pppp1ppp/8/8/3pP3/8/PPPP1PPP/RNBQKBNR b Qq e3 0 1", BoardSquare.e3)]
    [TestCase("rnbqkbnr/ppppp1pp/8/8/4pP2/8/PPPPP1PP/RNBQKBNR b Qq f3 0 1", BoardSquare.f3)]
    [TestCase("rnbqkbnr/pp1ppppp/8/1Pp5/8/8/P1PPPPPP/RNBQKBNR w KQkq c6 0 1", BoardSquare.c6)]
    [TestCase("rnbqkbnr/ppp1pppp/8/2Pp4/8/8/PP1PPPPP/RNBQKBNR w KQkq d6 0 1", BoardSquare.d6)]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", BoardSquare.noSquare)]
    public void EnPassant(string fen, BoardSquare expectedEnPassantSquare)
    {
        var result = ParseFEN(fen);

        Assert.AreEqual(expectedEnPassantSquare, result.EnPassant);
    }

    [TestCase("8/8/8/8/8/8/8/8 w KQkq e6 0 1")]
    [TestCase("8/8/8/8/8/8/8/8 w KQkq e7 0 1")]
    [TestCase("rnbqkbnr/pppp1ppp/8/8/3pP3/8/PPPP1PPP/RNBQKBNR b Qq a3 0 1")]  // e3 could be
    [TestCase("rnbqkbnr/ppppp1pp/8/8/4pP2/8/PPPPP1PP/RNBQKBNR b Qq b3 0 1")]  // f3 could be
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq i1 0 1")]
    [TestCase("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq i3 0 1")]
    [TestCase("8/8/Q7/P7/1p6/8/8/8 w - b3 0 1", Description = "Wrong EnPassant square")]
    [TestCase("8/8/8/1P6/p7/q7/8/8 b - b6 0 1", Description = "Wrong EnPassant square")]
    public void EnPassant_Error(string fen)
    {
        Assert.Throws<LynxException>(() => ParseFEN(fen));
    }

    [TestCase("K6k/8/8/8/8/8/8/8 w KQkq - 0 1", 0)]
    [TestCase("K6k/8/8/8/8/8/8/8 w KQkq - 1 1", 1)]
    [TestCase("K6k/8/8/8/8/8/8/8 w KQkq - 51 1", 51)]
    public void HalfMoveClock(string fen, int expectedHalfMoves)
    {
        var result = ParseFEN(fen);

        Assert.AreEqual(expectedHalfMoves, result.HalfMoveClock);
    }

    private static ParseFENResult ParseFEN(string fen) =>
        FENParser.ParseFEN(fen,
            new Bitboard[Position.PieceTypeBitboardsLength],
            new Bitboard[Position.ColorBitboardsLength],
            new int[Position.BoardLength]);

    /// <summary>
    /// One bitboard per colored <see cref="Piece"/>, indexed by <see cref="Piece"/>
    /// </summary>
    private static Bitboard[] ColoredPieceBitboards(ReadOnlySpan<Bitboard> pieceTypeBitboards, ReadOnlySpan<Bitboard> colorBitboards)
    {
        var pieceBitboards = new Bitboard[Position.PieceCount];

        for (int pieceType = 0; pieceType < Position.PieceTypeBitboardsLength; ++pieceType)
        {
            pieceBitboards[pieceType] = pieceTypeBitboards[pieceType] & colorBitboards[(int)Side.White];
            pieceBitboards[pieceType + 6] = pieceTypeBitboards[pieceType] & colorBitboards[(int)Side.Black];
        }

        return pieceBitboards;
    }

    //[TestCase("8/8/8/8/8/8/8/8 w KQkq - 0 1", 1)]
    //[TestCase("8/8/8/8/8/8/8/8 w KQkq - 0 50", 50)]
    //[TestCase("8/8/8/8/8/8/8/8 w KQkq - 0 100", 100)]
    //public void FullMoveCounter(string fen, int expectedFullMoveCounter)
    //{
    //    var result = ParseFEN(fen);

    //    Assert.AreEqual(expectedFullMoveCounter, result.FullMoveCounter);
    //}
}