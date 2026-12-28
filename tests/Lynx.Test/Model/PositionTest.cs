using Lynx.Model;
using NUnit.Framework;

using static Lynx.EvaluationConstants;
using static Lynx.EvaluationParams;
using static Lynx.Utils;

namespace Lynx.Test.Model;

public unsafe class PositionTest
{
    [TestCase(Constants.InitialPositionFEN)]
    [TestCase(Constants.TrickyTestPositionFEN)]
    [TestCase(Constants.TrickyTestPositionReversedFEN)]
    [TestCase(Constants.KillerTestPositionFEN)]
    [TestCase("r2q1rk1/ppp2ppp/2n1bn2/2b1p3/3pP3/3P1NPP/PPP1NPB1/R1BQ1RK1 b - - 0 1")]
    public void FEN(string fen)
    {
        var position = new Position(fen);
        Assert.AreEqual(fen, position.FEN());

        var newPosition = new Position(position);
        Assert.AreEqual(fen, newPosition.FEN());
    }


    [Test]
    public void FEN_EnPassantWhite()
    {
        var position = new Position("rnbqkb1r/p1pp1pp1/1p4np/8/P2P1p2/8/1PP1PPPP/RNBQKB1R w KQkq - 1 3");
        var move = MoveGenerator.GenerateAllMoves(position).First(m => m.UCIString() == "e2e4");
        position.MakeMove(move);

        var result = position.FEN();

        Assert.True(result.Contains("e3"));
    }

    [Test]
    public void FEN_EnPassantBlack()
    {
        var position = new Position("rnbqk1nr/1p2p1bp/p2p4/3P1p2/8/P2B1P2/RP2N1PP/1NBQ1RK1 b kq - 0 8");
        var move = MoveGenerator.GenerateAllMoves(position).First(m => m.UCIString() == "e7e5");
        position.MakeMove(move);

        var result = position.FEN();

        Assert.True(result.Contains("e6"));
    }

    [Test]
    public void FEN_NotEnPassantWhite()
    {
        var position = new Position("rnbqk1nr/pp1pbpp1/7p/1Pp1p3/N7/8/P1PPPPPP/R1BQKBNR w KQkq - 0 1");
        var move = MoveGenerator.GenerateAllMoves(position).First(m => m.UCIString() == "e2e4");
        position.MakeMove(move);

        var result = position.FEN();

        Assert.False(result.Contains("e3"));
    }

    [Test]
    public void FEN_NotEnPassantBlack()
    {
        var position = new Position("r1bqkb1r/ppp1pp1p/2n5/3p2P1/3P2n1/4PN2/PPP1KP2/RNBQ1B1R b kq - 0 1");
        var move = MoveGenerator.GenerateAllMoves(position).First(m => m.UCIString() == "e7e5");
        position.MakeMove(move);

        var result = position.FEN();

        Assert.False(result.Contains("e6"));
    }

    [TestCase(Constants.InitialPositionFEN)]
    [TestCase(Constants.TrickyTestPositionFEN)]
    [TestCase(Constants.TrickyTestPositionReversedFEN)]
    [TestCase(Constants.KillerTestPositionFEN)]
    [TestCase(Constants.CmkTestPositionFEN)]
    public void CloneConstructor(string fen)
    {
        // Arrange
        var position = new Position(fen);

        // Act
        var clonedPosition = new Position(position);

        // Assert
        Assert.AreEqual(position.FEN(), clonedPosition.FEN());
        Assert.AreEqual(position.UniqueIdentifier, clonedPosition.UniqueIdentifier);
        Assert.AreEqual(position.Side, clonedPosition.Side);
        Assert.AreEqual(position.Castle, clonedPosition.Castle);
        Assert.AreEqual(position.EnPassant, clonedPosition.EnPassant);

        for (int piece = 0; piece < Position.PieceBitboardsLength; ++piece)
        {
            Assert.AreEqual(position.PieceBitboards[piece], clonedPosition.PieceBitboards[piece]);
        }

        for (int occupancy = 0; occupancy < Position.OccupancyBitboardsLength; ++occupancy)
        {
            Assert.AreEqual(position.OccupancyBitboards[occupancy], clonedPosition.OccupancyBitboards[occupancy]);
        }

        // Act: modify original, to ensure they're not sharing references to the same memory object
        for (int piece = 0; piece < Position.PieceBitboardsLength; ++piece)
        {
            position.PieceBitboards[piece].ResetLS1B();
            position.PieceBitboards[piece].SetBit((int)BoardSquare.e5 + piece);
        }

        for (int occupancy = 0; occupancy < Position.OccupancyBitboardsLength; ++occupancy)
        {
            position.OccupancyBitboards[occupancy].ResetLS1B();
            position.OccupancyBitboards[occupancy].SetBit((int)BoardSquare.g7 + occupancy);
        }

        // Assert
        for (int piece = 0; piece < Position.PieceBitboardsLength; ++piece)
        {
            Assert.AreNotEqual(position.PieceBitboards[piece], clonedPosition.PieceBitboards[piece]);
        }

        for (int occupancy = 0; occupancy < Position.OccupancyBitboardsLength; ++occupancy)
        {
            Assert.AreNotEqual(position.OccupancyBitboards[occupancy], clonedPosition.OccupancyBitboards[occupancy]);
        }
    }

    [TestCase(Constants.EmptyBoardFEN)]
    [TestCase("K/8/8/8/8/8/8/8 w - - 0 1")]
    [TestCase("K/8/8/8/8/8/8/8 b - - 0 1")]
    [TestCase("k/8/8/8/8/8/8/8 w - - 0 1")]
    [TestCase("k/8/8/8/8/8/8/8 b - - 0 1")]
    public void MissingKings(string fen)
    {
        Assert.Throws<LynxException>(() => new Position(fen));
    }

    [Explicit]
    [Category(Categories.LongRunning)]  // Can't run on debug due to position validation
    [TestCase(Constants.InitialPositionFEN, true)]
    [TestCase("r1k5/1K6/8/8/8/8/8/8 w - - 0 1", false)]
    [TestCase("r1bqkbnr/pppp2pp/2n2p2/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR w KQkq - 0 1", false)]
    [TestCase("r1bqkbnr/pppp2pp/2n2p2/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR b KQkq - 0 1", true)]
    [TestCase("r1bqk1nr/pppp2pp/2n2p2/4p3/1bB1P3/3P4/PPP2PPP/RNBQK1NR b KQkq - 0 1", false)]
    [TestCase("r1bqk1nr/pppp2pp/2n2p2/4p3/1bB1P3/3P4/PPP2PPP/RNBQK1NR w KQkq - 0 1", true)]
    [TestCase("r1k5/1K6/8/8/8/8/8/8 w - - 0 1", false)]
    public void IsValid(string fen, bool shouldBeValid)
    {
        Assert.AreEqual(shouldBeValid, new Position(fen).IsValid());
    }

    [Explicit]
    [Category(Categories.LongRunning)]  // Can't run on debug due to position validation
    [TestCase(Constants.EmptyBoardFEN, false, Ignore = "WasProduceByAValidMove doesn't check the presence of both kings on the board")]
    [TestCase("K/8/8/8/8/8/8/8 w - - 0 1", false, Ignore = "WasProduceByAValidMove doesn't check the presence of both kings on the board")]
    [TestCase("K/8/8/8/8/8/8/8 b - - 0 1", false, Ignore = "WasProduceByAValidMove doesn't check the presence of both kings on the board")]
    [TestCase("k/8/8/8/8/8/8/8 w - - 0 1", false, Ignore = "WasProduceByAValidMove doesn't check the presence of both kings on the board")]
    [TestCase("k/8/8/8/8/8/8/8 b - - 0 1", false, Ignore = "WasProduceByAValidMove doesn't check the presence of both kings on the board")]
    [TestCase(Constants.InitialPositionFEN, true)]
    [TestCase("r1bqkbnr/pppp2pp/2n2p2/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR w KQkq - 0 1", false)]
    [TestCase("r1bqkbnr/pppp2pp/2n2p2/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR b KQkq - 0 1", true)]
    [TestCase("r1bqk1nr/pppp2pp/2n2p2/4p3/1bB1P3/3P4/PPP2PPP/RNBQK1NR b KQkq - 0 1", false)]
    [TestCase("r1bqk1nr/pppp2pp/2n2p2/4p3/1bB1P3/3P4/PPP2PPP/RNBQK1NR w KQkq - 0 1", true)]
    public void WasProduceByAValidMove(string fen, bool shouldBeValid)
    {
        Assert.AreEqual(shouldBeValid, new Position(fen).WasProduceByAValidMove());
    }

    [Explicit]
    [Category(Categories.LongRunning)]  // Can't run on debug due to position validation
    [TestCase("rnbqkbnr/ppp1pppp/3p4/1B6/8/4P3/PPPP1PPP/RNBQK1NR b KQkq - 1 2", true)]
    [TestCase("rnbqkbnr/ppp1pppp/3p4/1B6/8/4P3/PPPP1PPP/RNBQK1NR w KQkq - 1 2", false)]
    [TestCase("rnbqk1nr/pppp1ppp/4p3/8/1b6/3P1N2/PPP1PPPP/RNBQKB1R w KQkq - 2 3", true)]
    [TestCase("rnbqk1nr/pppp1ppp/4p3/8/1b6/3P1N2/PPP1PPPP/RNBQKB1R b KQkq - 2 3", false)]

    [TestCase("rnb1k1nr/pppp1ppp/4p3/8/1b6/3P3P/PPP1PPP1/RNB1KBNR w KQkq - 1 3", true)]
    [TestCase("rnb1k1nr/pppp1ppp/4p3/8/1b6/3P3P/PPP1PPP1/RNB1KBNR b KQkq - 1 3", false)]
    [TestCase("rnb1k1nr/pppp1ppp/4p3/8/1b6/3P3P/PPP1PPP1/RNB1KBNR w KQkq - 1 3", true)]
    [TestCase("rnb1k1nr/pppp1ppp/4p3/8/1b6/3P3P/PPP1PPP1/RNB1KBNR b KQkq - 1 3", false)]
    public void IsInCheck(string fen, bool positionInCheck)
    {
        var position = new Position(fen);

        Assert.AreEqual(positionInCheck, position.IsInCheck());
    }

    [TestCase("7k/8/8/8/8/3B4/1K6/6Q1 b - - 0 1", 0)]
    [TestCase("7K/8/8/8/8/3b4/1k6/6q1 w - - 0 1", 0)]
    [TestCase("8/5K2/7p/6pk/6p1/6P1/7P/8 b - - 0 1", 0)]
    [TestCase("8/7p/6p1/6P1/6PK/5k1P/8/8 w - - 0 1", 0)]
    [TestCase("7k/8/8/8/8/8/1K5R/6R1 b - - 0 1", -CheckMateBaseEvaluation)]
    [TestCase("7K/8/8/8/8/8/1k5r/6r1 w - - 0 1", -CheckMateBaseEvaluation)]
    public void EvaluateFinalPosition(string fen, int expectedEvaluationValue)
    {
        // Arrange
        var position = new Position(fen);
        Assert.IsEmpty(MoveGenerator.GenerateAllMoves(position).Where(move =>
        {
            var newPosition = new Position(position);
            newPosition.MakeMove(move);
            return newPosition.IsValid();
        }));
        var isInCheck = position.IsInCheck();

        // Act
        var noDepthResult = Position.EvaluateFinalPosition(default, isInCheck);
        var depthOneResult = Position.EvaluateFinalPosition(1, isInCheck);
        var depthTwoResult = Position.EvaluateFinalPosition(2, isInCheck);

        if (expectedEvaluationValue < 0)
        {
            Assert.AreEqual(expectedEvaluationValue, noDepthResult);

            Assert.True(noDepthResult < depthOneResult);
            Assert.True(depthOneResult < depthTwoResult);
        }
    }

    [TestCase("8/k7/8/3B4/8/8/8/7K w - - 0 1", Description = "B")]
    [TestCase("8/k7/8/3b4/8/8/8/7K w - - 0 1", Description = "b")]
    [TestCase("k7/8/8/3N4/8/8/8/7K w - - 0 1", Description = "N")]
    [TestCase("k7/8/8/3N4/8/8/8/7K w - - 0 1", Description = "n")]
    [TestCase("k7/8/8/2NN4/8/8/8/7K w - - 0 1", Description = "N+N")]
    [TestCase("k7/8/8/2nn4/8/8/8/7K w - - 0 1", Description = "n+n")]
    [TestCase("k7/8/8/3B4/8/8/8/6K1 b - - 0 1", Description = "B")]
    [TestCase("k7/8/8/3b4/8/8/8/6K1 b - - 0 1", Description = "b")]
    [TestCase("k7/8/8/3N4/8/8/8/7K b - - 0 1", Description = "N")]
    [TestCase("k7/8/8/3N4/8/8/8/7K b - - 0 1", Description = "n")]
    [TestCase("k7/8/8/2NN4/8/8/8/7K b - - 0 1", Description = "N+N")]
    [TestCase("k7/8/8/2nn4/8/8/8/7K b - - 0 1", Description = "n+n")]
    public void StaticEvaluation_DrawDueToLackOfMaterial(string fen)
    {
        var position = new Position(fen);

        Assert.AreEqual(DrawScore, position.StaticEvaluation().Score);
    }

    [TestCase("4k3/8/8/7Q/7q/8/4K3/8 w - - 0 1", "4k3/8/8/7Q/7q/8/8/4K3 w - - 0 1", Description = "King in 7th rank with queens > King in 8th rank with queens", IgnoreReason = "Can't understand PSQT any more")]
    [TestCase("4k3/p7/8/8/8/8/P3K3/8 w - - 0 1", "4k3/p7/8/8/8/8/P7/4K3 w - - 0 1", Description = "King in 7th rank without queens > King in 8th rank without queens", IgnoreReason = "Can't understand PSQT any more")]
    [TestCase("4k3/7p/8/8/4K3/8/7P/8 w - - 0 1", "4k3/7p/8/q7/4K3/Q7/7P/8 w - - 0 1", Description = "King in the center without queens > King in the center with queens", IgnoreReason = "Can't understand PSQT any more")]
    public void StaticEvaluation_KingEndgame(string fen1, string fen2)
    {
        Assert.Greater(new Position(fen1).StaticEvaluation().Score, new Position(fen2).StaticEvaluation().Score);
    }

    /// <summary>
    /// 8   . . . . k . . .
    /// 7   . p p p . . . .
    /// 6   . . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . . . . . . .
    /// 2   P P . P . . . .
    /// 1   . . . . K . . .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("7k/1ppp2pp/8/8/8/8/PP1P2PP/7K w - - 0 1")]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("3k4/3p2pp/8/8/8/8/4PPP1/3K4 b - - 0 1")]
    public void StaticEvaluation_IsolatedPawnPenalty(string fen)
    {
        Position position = new Position(fen);
        int evaluation = AdditionalPieceEvaluation(position, Piece.P)
            - AdditionalPieceEvaluation(position, Piece.p);

        if (position.Side == Side.Black)
        {
            evaluation = -evaluation;
        }

        var expectedEval = UnpackMG(IsolatedPawnPenalty[Constants.File((int)BoardSquare.d3)]) - UnpackMG(PawnPhalanxBonus[1]);

        Assert.AreEqual(expectedEval, evaluation);
    }

    /// <summary>
    /// 8   . . . . k . . .
    /// 7   p p p . . . . .
    /// 6   . . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   P . . . . . . .
    /// 2   P P . . . . . .
    /// 1   . . . . K . . .
    ///     a b c d e f g h
    /// </summary>
    //[TestCase("4k3/ppp5/8/8/8/P7/PP6/4K3 w - - 0 1")]
    ///// <summary>
    ///// Previous one mirrored
    ///// </summary>
    ///// <param name="fen"></param>
    //[TestCase("3k4/6pp/7p/8/8/8/5PPP/3K4 b - - 0 1")]
    //public void StaticEvaluation_DoublePawnPenalty(string fen)
    //{
    //    Position position = new Position(fen);
    //    int evaluation = AdditionalPieceEvaluation(position, Piece.P)
    //        - AdditionalPieceEvaluation(position, Piece.p);

    //    if (position.Side == Side.Black)
    //    {
    //        evaluation = -evaluation;
    //    }

    //    Assert.AreEqual(4 * Configuration.EngineSettings.DoubledPawnPenalty.MG, evaluation);
    //}

    /// <summary>
    /// Illegal position, but avoids any positional bonuses
    /// 8   . . . . k . . .
    /// 7   p p p . . p p p
    /// 6   . . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   P . . . . . . .
    /// 2   P P . . . . P P
    /// 1   P . . . K . . .
    ///     a b c d e f g h
    /// </summary>
    //[TestCase("7k/ppp2ppp/8/8/8/P7/PP4PP/P6K w - - 0 1")]
    ///// <summary>
    ///// Previous one mirrored
    ///// </summary>
    ///// <param name="fen"></param>
    //[TestCase("k6p/pp4pp/7p/8/8/8/PPP2PPP/K7 b - - 0 1")]
    //public void StaticEvaluation_TriplePawnPenalty(string fen)
    //{
    //    Position position = new Position(fen);
    //    int evaluation = AdditionalPieceEvaluation(position, Piece.P)
    //        - AdditionalPieceEvaluation(position, Piece.p);

    //    if (position.Side == Side.Black)
    //    {
    //        evaluation = -evaluation;
    //    }

    //    Assert.AreEqual(9 * Configuration.EngineSettings.DoubledPawnPenalty.MG, evaluation);
    //}

    /// <summary>
    /// 8   . . . . . . k .
    /// 7   p p . . . . . .
    /// 6   p . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . . . . . . .
    /// 2   P P . P . . . .
    /// 1   . . . . . . K .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("6k1/pp6/p7/8/8/8/PP1P4/6K1 w - - 0 1", BoardSquare.d2)]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("1k6/3p2pp/8/8/8/7P/6PP/1K6 b - - 0 1", BoardSquare.d7)]

    /// <summary>
    /// 8   . . . . . . k .
    /// 7   p p . . . . . .
    /// 6   p . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . . P . . . .
    /// 2   P P . . . . . .
    /// 1   . . . . . . K .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("6k1/pp6/p7/8/8/3P4/PP6/6K1 w - - 0 1", BoardSquare.d3)]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("1k6/6pp/3p4/8/8/7P/6PP/1K6 b - - 0 1", BoardSquare.d6)]

    /// <summary>
    /// 8   . . . . . . k .
    /// 7   p p . . . . . .
    /// 6   p . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . P . . . .
    /// 3   . . . . . . . .
    /// 2   P P . . . . . .
    /// 1   . . . . . . K .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("6k1/pp6/p7/8/3P4/8/PP6/6K1 w - - 0 1", BoardSquare.d4)]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("1k6/6pp/8/3p4/8/7P/6PP/1K6 b - - 0 1", BoardSquare.d5)]

    /// <summary>
    /// 8   . . . . . . k .
    /// 7   p p . . . . . .
    /// 6   p . . . . . . .
    /// 5   . . . P . . . .
    /// 4   . . . . . . . .
    /// 3   . . . . . . . .
    /// 2   P P . . . . . .
    /// 1   . . . . . . K .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("6k1/pp6/p7/3P4/8/8/PP6/6K1 w - - 0 1", BoardSquare.d5)]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("1k6/6pp/8/8/3p4/7P/6PP/1K6 b - - 0 1", BoardSquare.d4)]

    /// <summary>
    /// 8   . . . . . . k .
    /// 7   p p . . . . . .
    /// 6   p . . P . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . . . . . . .
    /// 2   P P . . . . . .
    /// 1   . . . . . . K .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("6k1/pp6/p2P4/8/8/8/PP6/6K1 w - - 0 1", BoardSquare.d6)]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("1k6/6pp/8/8/8/3p3P/6PP/1K6 b - - 0 1", BoardSquare.d3)]

    /// <summary>
    /// 8   . . . . . . k .
    /// 7   p p . P . . . .
    /// 6   p . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . . . . . . .
    /// 2   P P . . . . . .
    /// 1   . . . . . . K .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("6k1/pp1P4/p7/8/8/8/PP6/6K1 w - - 0 1", BoardSquare.d7)]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("1k6/6pp/8/8/8/7P/3p2PP/1K6 b - - 0 1", BoardSquare.d2)]
    public void StaticEvaluation_PassedPawnBonus(string fen, BoardSquare square)
    {
        var position = new Position(fen);
        int evaluation = AdditionalPieceEvaluation(position, Piece.P)
            - AdditionalPieceEvaluation(position, Piece.p);

        var rank = Constants.Rank((int)square);
        var passedPawnsMask = Masks.WhitePassedPawnMasks[(int)square];

        if (position.Side == Side.Black)
        {
            evaluation = -evaluation;
            rank = 7 - rank;
            passedPawnsMask = Masks.BlackPassedPawnMasks[(int)square];
        }

        var whiteKingDistance = Constants.ChebyshevDistance[(int)square][position.PieceBitboards[(int)Piece.K].GetLS1BIndex()];
        var blackKingDistance = Constants.ChebyshevDistance[(int)square][position.PieceBitboards[(int)Piece.k].GetLS1BIndex()];

        var friendlyKingDistance = position.Side == Side.White
            ? whiteKingDistance
            : blackKingDistance;

        var enemyKingDistance = position.Side == Side.White
            ? blackKingDistance
            : whiteKingDistance;

        var expectedEval = 0;
        if ((passedPawnsMask & position.OccupancyBitboards[OppositeSide((int)position.Side)]) == 0)
        {
            expectedEval += UnpackMG(PassedPawnNoEnemiesAheadBonus[0][rank]);
            expectedEval += UnpackMG(PassedPawnNoEnemiesAheadEnemyBonus[0][rank]);
        }

        Assert.AreEqual(
            expectedEval
            //(-4 * Configuration.EngineSettings.DoubledPawnPenalty.MG)
            + UnpackMG(IsolatedPawnPenalty[Constants.File((int)square)])
            + UnpackMG(PassedPawnBonus[0][rank])
            + UnpackMG(PassedPawnEnemyBonus[0][rank])
            + UnpackMG(FriendlyKingDistanceToPassedPawnBonus[friendlyKingDistance])
            + UnpackMG(EnemyKingDistanceToPassedPawnPenalty[enemyKingDistance]),

            evaluation);
    }

    /// <summary>
    /// 8   . . . . k . . r
    /// 7   p . . . . . . p
    /// 6   . . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . . . . . . .
    /// 2   . . P . . . . P
    /// 1   R . . . K . . .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("4k2r/p6p/8/8/8/8/2P4P/R3K3 w - - 0 1", 10, 3, 0)]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("3k3r/p4p2/8/8/8/8/P6P/R2K4 b - - 0 1", 10, 3, 7)]
    public void StaticEvaluation_SemiOpenFileRookBonus(string fen, int rookMobilitySideToMove, int rookMobilitySideNotToMove, int semiopenFile)
    {
        Position position = new Position(fen);
        int evaluation = AdditionalPieceEvaluation(position, Piece.R)
            - AdditionalPieceEvaluation(position, Piece.r);

        if (position.Side == Side.Black)
        {
            evaluation = -evaluation;
        }

        Assert.AreEqual(
            UnpackMG(SemiOpenFileRookBonus[0][semiopenFile])
                + UnpackMG(SemiOpenFileRookEnemyBonus[0][semiopenFile])
                + UnpackMG(RookMobilityBonus[rookMobilitySideToMove]) - UnpackMG(RookMobilityBonus[rookMobilitySideNotToMove]),
            evaluation);
    }

    /// <summary>
    /// 8   . . . . k . . r
    /// 7   p . . . . . . p
    /// 6   . . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . . . . . . .
    /// 2   . . P . . . . P
    /// 1   . R . . K . . .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("7r/2p1k2p/8/8/8/8/2P1K2P/1R6 w - - 0 1", 13, 7, 1)]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("6r1/p2k1p2/8/8/8/8/P2K1P2/R7 b - - 0 1", 13, 7, 6)]
    public void StaticEvaluation_OpenFileRookBonus(string fen, int rookMobilitySideToMove, int rookMobilitySideNotToMove, int openFile)
    {
        Position position = new Position(fen);
        int evaluation = AdditionalPieceEvaluation(position, Piece.R)
            - AdditionalPieceEvaluation(position, Piece.r);

        if (position.Side == Side.Black)
        {
            evaluation = -evaluation;
        }

        Assert.AreEqual(
            UnpackMG(OpenFileRookBonus[0][openFile])
            + UnpackMG(OpenFileRookEnemyBonus[0][openFile])
            + UnpackMG(RookMobilityBonus[rookMobilitySideToMove]) - UnpackMG(RookMobilityBonus[rookMobilitySideNotToMove]),
            evaluation);
    }

    /// <summary>
    /// 8   . . . . k . . r
    /// 7   p . . . . . . r
    /// 6   . . . . . . . p
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . . . . . . .
    /// 2   R . . P . . . P
    /// 1   R . . K . . . .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("4k2r/p6r/7p/8/8/8/R2P3P/R2K4 w - - 0 1", 10, 9, 0, IgnoreReason = "A pain to maintain, broken by total king ring attacks")]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("4k2r/p3p2r/8/8/8/P7/R6P/R2K4 b - - 0 1", 10, 9, 7, IgnoreReason = "A pain to maintain, broken by total king ring attacks")]
    public void StaticEvaluation_DoubleSemiOpenFileRookBonus(string fen, int rookMobilitySideToMove, int rookMobilitySideNotToMove, int semiopenFile)
    {
        Position position = new Position(fen);
        int evaluation = AdditionalPieceEvaluation(position, Piece.R)
            - AdditionalPieceEvaluation(position, Piece.r);

        if (position.Side == Side.Black)
        {
            evaluation = -evaluation;
        }

        Assert.AreEqual(
            (2 * UnpackMG(SemiOpenFileRookBonus[0][semiopenFile]))
            + (2 * UnpackMG(SemiOpenFileRookEnemyBonus[0][semiopenFile]))
            + UnpackMG(RookMobilityBonus[rookMobilitySideToMove]) - UnpackMG(RookMobilityBonus[rookMobilitySideNotToMove]),
        evaluation);
    }

    /// <summary>
    /// 8   . r . . . . . k
    /// 7   . r . . . . . p
    /// 6   . . p . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . P . . . . .
    /// 2   . . R . . . . P
    /// 1   . . R . . . . K
    ///     a b c d e f g h
    /// </summary>
    [TestCase("1r5k/1r5p/2p5/8/8/2P5/2R4P/2R4K w - - 0 1", 7, 12, 1)]   // Counting only second rank rooks
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("k4r2/p4r2/5p2/8/8/5P2/P5R1/K5R1 b - - 0 1", 7, 12, 6)]
    public void StaticEvaluation_DoubleOpenFileRookBonus(string fen, int rookMobilitySideToMove, int rookMobilitySideNotToMove, int openFile)
    {
        Position position = new Position(fen);
        int evaluation = AdditionalPieceEvaluation(position, Piece.R)
            - AdditionalPieceEvaluation(position, Piece.r);

        if (position.Side == Side.Black)
        {
            evaluation = -evaluation;
        }

        Assert.AreEqual(
            (-2 * UnpackMG(OpenFileRookBonus[0][openFile]))
            + (-2 * UnpackMG(OpenFileRookEnemyBonus[0][openFile]))
            + UnpackMG(RookMobilityBonus[rookMobilitySideToMove])
            - UnpackMG(RookMobilityBonus[rookMobilitySideNotToMove]),
            evaluation);
    }

    /// <summary>
    /// No rooks = no bonus or penalty
    /// 8   . . . . . . k .
    /// 7   p . p . . . p p
    /// 6   . . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . . . . . . .
    /// 2   P . P . . . P P
    /// 1   . K . . . . . .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("6k1/p1p3pp/8/8/8/8/P1P3PP/1K6 w - - 0 1")]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("6k1/pp3p1p/8/8/8/8/PP3P1P/1K6 b - - 0 1")]
    [Ignore("Broken by virtual king mobility")]
    public void StaticEvaluation_NoOpenFileKingPenalty(string fen)
    {
        Position position = new Position(fen);
        int evaluation = AdditionalKingEvaluation(position, Piece.K)
            - AdditionalKingEvaluation(position, Piece.k);

        if (position.Side == Side.Black)
        {
            evaluation = -evaluation;
        }

        Assert.AreEqual(0, evaluation);
    }

#pragma warning disable S4144 // Methods should not have identical implementations
    /// <summary>
    /// No rooks = no bonus or penalty
    /// 8   . . . . . . k .
    /// 7   p . p . . . p p
    /// 6   . . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . . . . . . .
    /// 2   P . P . . . P P
    /// 1   . K . . . . . .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("6k1/pp1p2pp/8/8/8/8/P1PP2PP/1K6 w - - 0 1")]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("6k1/pp2pp1p/8/8/8/8/PP2P1PP/1K6 b - - 0 1")]
    public void StaticEvaluation_NoSemiOpenFileKingPenalty(string fen)
    {
        Position position = new Position(fen);
        int evaluation = AdditionalKingEvaluation(position, Piece.K)
            - AdditionalKingEvaluation(position, Piece.k);

        if (position.Side == Side.Black)
        {
            evaluation = -evaluation;
        }

        Assert.AreEqual(0, evaluation);
    }
#pragma warning restore S4144 // Methods should not have identical implementations

    /// <summary>
    /// 8   . k . . . . . n
    /// 7   . . . . . p p p
    /// 6   . . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . . . . . . .
    /// 2   P P P . . . . .
    /// 1   . K . . . . . N
    ///     a b c d e f g h
    /// </summary>
    [TestCase("1k5n/5ppp/8/8/8/8/PPP5/1K5N w - - 0 1", 3)]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("n5k1/5ppp/8/8/8/8/PPP5/N5K1 b - - 0 1", 3)]
    /// <summary>
    /// 8   . k . . . b . b
    /// 7   . . . . . n n n
    /// 6   . . . . . . . .
    /// 5   . . . . . . . .
    /// 4   . . . . . . . .
    /// 3   . . . . . . . .
    /// 2   N N N . . . . .
    /// 1   B K B . . . . .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("1k3b1b/5nnn/8/8/8/8/NNN5/BKB5 w - - 0 1", 5)]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("5bkb/5nnn/8/8/8/8/NNN5/B1B3K1 b - - 0 1", 5)]
    [Ignore("Broken by virtual king mobility")]
    public void StaticEvaluation_KingShieldBonus(string fen, int surroundingPieces)
    {
        Position position = new Position(fen);
        int evaluation = AdditionalKingEvaluation(position, Piece.K)
            - AdditionalKingEvaluation(position, Piece.k);

        if (position.Side == Side.Black)
        {
            evaluation = -evaluation;
        }

        Assert.AreEqual(surroundingPieces * UnpackEG(KingShieldBonus), evaluation);
    }

    [TestCase("7k/8/8/8/8/8/5PP1/3q2K1 w - - 0 1", 1, 0, Description = "f1, only protected by the king. f3 is protected by a pawn")]
    [TestCase("3Q2k1/5pp1/8/8/8/8/8/7K b - - 0 1", 0, 1, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/8/8/3B4/5PP1/3q2K1 w - - 0 1", 0, 2, Description = "f1 is protected by a bishop, which attacks g6 and h7")]
    [TestCase("3Q2k1/5pp1/3b4/8/8/8/8/7K b - - 0 1", 2, 0, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/8/8/3Q4/5PP1/3q2K1 w - - 0 1", 1, 2, Description = "f1 is protected by the queen, which does not count, and which attacks g6 and h7")]
    [TestCase("3Q2k1/5pp1/3q4/8/8/8/8/7K b - - 0 1", 2, 1, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/8/8/6P1/5PK1/3q4 w - - 0 1", 4, 0, Description = "f1, g1, h1 and f3")]
    [TestCase("3Q4/5pk1/6p1/8/8/8/8/7K b - - 0 1", 0, 4, Description = "Previous one mirrored")]
    public void StaticEvaluation_WeakKingRingSquares(string fen, int whiteCount, int blackCount)
    {
        var position = new Position(fen);

        Span<Bitboard> buffer = stackalloc Bitboard[EvaluationContext.RequiredBufferSize];
        var evaluationContext = new EvaluationContext(buffer);
        position.StaticEvaluation(0, new PawnTableElement[Constants.KingPawnHashSize], ref evaluationContext);

        Assert.AreEqual(whiteCount, Position.WeakKingRingSquares(ref evaluationContext, position.WhiteKingSquare, (int)Side.White, (int)Side.Black));
        Assert.AreEqual(blackCount, Position.WeakKingRingSquares(ref evaluationContext, position.BlackKingSquare, (int)Side.Black, (int)Side.White));
    }

    [TestCase("7k/Q7/8/8/8/8/8/K7 w - - 0 1", BoardSquare.a8, true, Description = "Not attacked")]
    [TestCase("k7/8/8/8/8/8/q7/7K b - - 0 1", BoardSquare.a1, true, Description = "Previous one mirrored")]
    [TestCase("7k/Q7/8/8/8/8/8/K7 w - - 0 1", BoardSquare.a1, false, Description = "Occupied by our king")]
    [TestCase("k7/8/8/8/8/8/q7/7K b - - 0 1", BoardSquare.a8, false, Description = "Previous one mirrored")]
    [TestCase("7k/Q7/8/8/8/8/8/K7 w - - 0 1", BoardSquare.h7, false, Description = "Attacked by the king, not supported")]
    [TestCase("k7/8/8/8/8/8/q7/7K b - - 0 1", BoardSquare.h2, false, Description = "Previous one mirrored")]
    [TestCase("7k/Q7/8/8/8/3B4/8/K7 w - - 0 1", BoardSquare.h7, true, Description = "Attacked by the king, supported by the bishop")]
    [TestCase("k7/8/3b4/8/8/8/q7/7K b - - 0 1", BoardSquare.h2, true, Description = "Previous one mirrored")]
    [TestCase("6qk/Q7/8/8/8/3B4/8/K7 w - - 0 1", BoardSquare.h7, false, Description = "Attacked by both king and queen, supported by the bishop")]
    [TestCase("k7/8/3b4/8/8/8/q7/6QK b - - 0 1", BoardSquare.h2, false, Description = "Previous one mirrored")]
    [TestCase("7k/4Q3/8/8/q7/8/5B2/1K6 w - - 0 1", BoardSquare.h4, true, Description = "Attacked by the queen, supported by the bishop")]
    [TestCase("1k6/5b2/8/Q7/8/8/4q3/7K b - - 0 1", BoardSquare.h5, true, Description = "Previous one mirrored")]
    [TestCase("7k/4Q3/8/8/r7/8/5B2/1K6 w - - 0 1", BoardSquare.h4, false, Description = "Attacked by a rook, supported by the bishop")]
    [TestCase("1k6/5b2/8/R7/8/8/4q3/7K b - - 0 1", BoardSquare.h5, false, Description = "Previous one mirrored")]
    public void StaticEvaluation_SafeCheckSquares(string fen, BoardSquare square, bool isSafe)
    {
        var position = new Position(fen);

        Span<Bitboard> buffer = stackalloc Bitboard[EvaluationContext.RequiredBufferSize];
        var evaluationContext = new EvaluationContext(buffer);
        position.StaticEvaluation(0, new PawnTableElement[Constants.KingPawnHashSize], ref evaluationContext);

        var safeSquares = position.SafeCheckSquares(ref evaluationContext, (int)position.Side, Utils.OppositeSide((int)position.Side));

        Assert.AreEqual(isSafe, safeSquares.GetBit((int)square));
    }

    /// <summary>
    /// White attacks increase the danger of the black king, and the other way around
    /// </summary>
    [TestCase("7k/8/5P2/8/8/8/8/K7 w - - 0 1", Piece.P, 1, 0, 0, Description = "g7")]
    [TestCase("k7/8/8/8/8/5p2/8/7K b - - 0 1", Piece.p, 1, 0, 0, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/4N3/8/8/8/K7 w - - 0 1", Piece.N, 1, 2, 0, Description = "g6. Nf7+ and Ng6+ are safe")]
    [TestCase("k7/8/8/8/4n3/8/8/7K b - - 0 1", Piece.n, 1, 2, 0, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/8/8/4B3/8/K7 w - - 0 1", Piece.B, 1, 1, 0, Description = "h6. Bd4+ is safe")]
    [TestCase("k7/8/4b3/8/8/8/8/7K b - - 0 1", Piece.b, 1, 1, 0, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/8/8/8/8/K5R1 w - - 0 1", Piece.R, 3, 1, 1, Description = "g6, g7 and g8. Rh1+ is safe, Rg8+ isn't")]
    [TestCase("k5r1/8/8/8/8/8/8/7K b - - 0 1", Piece.r, 3, 1, 1, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/8/8/1K6/8/6Q1 w - - 0 1", Piece.Q, 3, 4, 2, Description = "g6, g7 and g8. Qa1+, Qd4+, Qh1+ and Qh2+ are safe, Qg7+ and Qg8+ aren't")]
    [TestCase("6q1/8/1k6/8/8/8/8/7K b - - 0 1", Piece.q, 3, 4, 2, Description = "Previous one mirrored")]
    public void StaticEvaluation_KingDanger(string fen, Piece piece, int ringAttacksCount, int safeChecksCount, int unsafeChecksCount)
    {
        var position = new Position(fen);

        Span<Bitboard> buffer = stackalloc Bitboard[EvaluationContext.RequiredBufferSize];
        var evaluationContext = new EvaluationContext(buffer);
        position.StaticEvaluation(0, new PawnTableElement[Constants.KingPawnHashSize], ref evaluationContext);

        var isWhite = piece <= Piece.K;
        var pieceType = (int)piece % 6;

        int[] ringAttackDanger = [KingDangerPawnRingAttack, KingDangerKnightRingAttack, KingDangerBishopRingAttack, KingDangerRookRingAttack, KingDangerQueenRingAttack];

        var expectedDanger = (ringAttacksCount * ringAttackDanger[pieceType])
            + (safeChecksCount * KingDangerSafeCheck[pieceType])
            + (unsafeChecksCount * KingDangerUnsafeCheck[pieceType]);

        Assert.AreEqual(isWhite ? 0 : expectedDanger, evaluationContext.WhiteKingDanger);
        Assert.AreEqual(isWhite ? expectedDanger : 0, evaluationContext.BlackKingDanger);
    }

    [TestCase(-1024, -128)]
    [TestCase(-128, -16)]
    [TestCase(0, 0)]
    [TestCase(128, 32)]
    [TestCase(512, 320)]
    [TestCase(1024, 1152)]
    [TestCase(MaxKingDanger, 4352)]
    [TestCase(MaxKingDanger + 1, 4352)]
    [TestCase(int.MaxValue, 4352)]
    public void KingDangerActivation(int danger, int expectedBonus)
    {
        Assert.AreEqual(expectedBonus, Position.AdjustKingDanger(danger));
    }

    /// <summary>
    /// 8   . . . . . . . k
    /// 7   . . . . . . . .
    /// 6   . . p . . . . .
    /// 5   . . N . . . . .
    /// 4   . P . . . . . .
    /// 3   . . . . . . . .
    /// 2   . . . . . . . .
    /// 1   . . . . . . . K
    ///     a b c d e f g h
    /// </summary>
    [TestCase("7k/8/2p5/2N5/1P6/8/8/7K w - - 0 1", 8, 1, 0, Description = "Outpost, blocked enemy pawn can't attack it")]
    [TestCase("7k/8/8/1p6/2n5/2P5/8/7K b - - 0 1", 8, 1, 0, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/N7/1P6/8/8/7K w - - 0 1", 4, 1, 0, Description = "Outpost, A file")]
    [TestCase("7k/8/8/1p6/n7/8/8/7K b - - 0 1", 4, 1, 0, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/2NP4/1P6/8/8/7K w - - 0 1", 8, 1, 0, Description = "Outpost that reaches another outpost (e6), only the first one counts")]
    [TestCase("7k/8/8/1p6/2np4/8/8/7K b - - 0 1", 8, 1, 0, Description = "Previous one mirrored")]
    [TestCase("7k/3p4/8/2N5/1P6/8/8/7K w - - 0 1", 7, 0, 0, Description = "Attackable by an enemy pawn after d7d6")]
    [TestCase("7k/8/8/1p6/2n5/8/3P4/7K b - - 0 1", 7, 0, 0, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/2N5/8/8/8/7K w - - 0 1", 8, 0, 0, Description = "Not protected by a pawn")]
    [TestCase("7k/8/8/8/2n5/8/8/7K b - - 0 1", 8, 0, 0, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/8/8/2N5/1P6/7K w - - 0 1", 8, 0, 0, Description = "Protected by a pawn, but in the 3rd rank")]
    [TestCase("7k/1p6/2n5/8/8/8/8/7K b - - 0 1", 8, 0, 0, Description = "Previous one mirrored")]
    [TestCase("7k/2N5/1P6/8/8/8/8/7K w - - 0 1", 6, 0, 0, Description = "Protected by a pawn, but in the 7th rank")]
    [TestCase("7k/8/8/8/8/1p6/2n5/7K b - - 0 1", 6, 0, 0, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/8/1P6/3N4/8/7K w - - 0 1", 7, 0, 1, Description = "Reachable outpost, c5")]
    [TestCase("7k/8/3n4/1p6/8/8/8/7K b - - 0 1", 7, 0, 1, Description = "Previous one mirrored")]
    [TestCase("7k/8/8/2B5/1P6/3N4/8/7K w - - 0 1", 7, 0, 0, Description = "Reachable outpost, but occupied by our own bishop")]
    [TestCase("7k/8/3n4/1p6/2b5/8/8/7K b - - 0 1", 7, 0, 0, Description = "Previous one mirrored")]
    public void StaticEvaluation_KnightOutposts(string fen, int mobilityCount, int outpostCount, int reachableOutpostCount)
    {
        Position position = new Position(fen);
        int evaluation = AdditionalPieceEvaluation(position, Piece.N)
            - AdditionalPieceEvaluation(position, Piece.n);

        if (position.Side == Side.Black)
        {
            evaluation = -evaluation;
        }

        var expectedEvaluation = UnpackMG(KnightMobilityBonus[mobilityCount])
            + (outpostCount * UnpackMG(KnightOutpostBonus))
            + (reachableOutpostCount * UnpackMG(KnightReachableOutpostBonus));

        Assert.AreEqual(expectedEvaluation, evaluation);
    }

    /// <summary>
    /// 8   n . . . k . . .
    /// 7   . p . . . . . .
    /// 6   . . . . . . . .
    /// 5   . . . b . . . .
    /// 4   . . . B . . . .
    /// 3   . . . . . . . .
    /// 2   . . . . . . P .
    /// 1   . . . . K . . N
    ///     a b c d e f g h
    /// </summary>
    [TestCase("n3k3/1n6/8/3b4/3B4/8/6N1/4K2N w - - 0 1", 13, 11)]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("n2k4/1n6/8/4b3/4B3/8/6N1/3K3N b - - 0 1", 13, 11)]
    /// <summary>
    /// 8   . . . . k . . .
    /// 7   . p . . . . . .
    /// 6   . .  p. . . . .
    /// 5   . . . b . . . .
    /// 4   . . . B . . . .
    /// 3   . . . . . P . .
    /// 2   . . . . . . P .
    /// 1   . . . . K . . .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("4k3/1n6/2n5/3b4/3B4/5N2/6N1/4K3 w - - 0 1", 13, 9)]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("3k4/1n6/2n5/4b3/4B3/5N2/6N1/3K4 b - - 0 1", 13, 9)]
    public void StaticEvaluation_BishopMobility(string fen, int sideToMoveMobilityCount, int nonSideToMoveMobilityCount)
    {
        Position position = new Position(fen);
        int evaluation = AdditionalPieceEvaluation(position, Piece.B)
            - AdditionalPieceEvaluation(position, Piece.b);

        if (position.Side == Side.Black)
        {
            evaluation = -evaluation;
        }

        Assert.AreEqual(UnpackMG(BishopMobilityBonus[sideToMoveMobilityCount]) - UnpackMG(BishopMobilityBonus[nonSideToMoveMobilityCount]), evaluation);
    }

    [TestCase("4k3/8/8/r7/8/8/8/R3K3 w - - 0 1", 3, 3, Description = "Both rooks attack a2, a3 and a4")]
    [TestCase("r3k3/8/8/8/R7/8/8/4K3 b - - 0 1", 3, 3, Description = "Previous one mirrored")]
    [TestCase("4k3/8/8/rp6/8/8/8/R3K3 w - - 0 1", 2, 3, Description = "a4 is protected by a black pawn")]
    [TestCase("r3k3/8/8/8/RP6/8/8/4K3 b - - 0 1", 3, 2, Description = "Previous one mirrored")]
    [TestCase("4k3/8/8/rp6/1N6/8/8/R3K3 w - - 0 1", 3, 3, Description = "a6 is now attacked by both sides, but a2 is attacked twice by white and only once by black")]
    [TestCase("r3k3/8/8/1n6/RP6/8/8/4K3 b - - 0 1", 3, 3, Description = "Previous one mirrored")]
    [TestCase("3rk3/8/8/8/R6r/8/8/3RK3 w - - 0 1", 13, 13, Description = "d4 is attacked twice by both sides")]
    [TestCase("3rk3/8/8/r6R/8/8/8/3RK3 b - - 0 1", 13, 13, Description = "Previous one mirrored")]
    public void StaticEvaluation_RestrictedSquares(string fen, int whiteCount, int blackCount)
    {
        var position = new Position(fen);

        Span<Bitboard> buffer = stackalloc Bitboard[EvaluationContext.RequiredBufferSize];
        var evaluationContext = new EvaluationContext(buffer);
        position.StaticEvaluation(0, new PawnTableElement[Constants.KingPawnHashSize], ref evaluationContext);

        Assert.AreEqual(whiteCount * RestrictedSquaresBonus, Position.RestrictedSquares(ref evaluationContext, (int)Side.White, (int)Side.Black));
        Assert.AreEqual(blackCount * RestrictedSquaresBonus, Position.RestrictedSquares(ref evaluationContext, (int)Side.Black, (int)Side.White));
    }

    /// <summary>
    /// 8   n . . . k . . .
    /// 7   . p . . . . . .
    /// 6   . . . . . . . .
    /// 5   . . . q . . . .
    /// 4   . . . Q . . . .
    /// 3   . . . . . . . .
    /// 2   . . . . . . P .
    /// 1   . . . . K . . N
    ///     a b c d e f g h
    /// </summary>
    [TestCase("n7/1p6/3k4/3q4/3Q4/3K4/6P1/7N w - - 0 1")]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("n7/1p6/4k3/4q3/4Q3/4K3/6P1/7N b - - 0 1")]
    /// <summary>
    /// 8   . . . . k . . .
    /// 7   . p . . . . . .
    /// 6   . . p . . . . .
    /// 5   . . . q . . . .
    /// 4   . . . Q . . . .
    /// 3   . . . . . P . .
    /// 2   . . . . . . P .
    /// 1   . . . . K . . .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("4k3/1p6/2p5/3q4/3Q4/5P2/6P1/4K3 w - - 0 1")]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("3k4/1p6/2p5/4q3/4Q3/5P2/6P1/3K4 b - - 0 1")]
    /// <summary>
    /// 8   n . . . k . . .
    /// 7   . p . . . . . .
    /// 6   . . . . . . . .
    /// 5   . . . q . . . .
    /// 4   . . . Q . . . .
    /// 3   . . . . . . . .
    /// 2   . . . . . . P .
    /// 1   . . . . K . . N
    ///     a b c d e f g h
    /// </summary>
    [TestCase("n7/1p6/3k4/3q4/3Q4/3K4/6P1/7N w - - 0 1")]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("n7/1p6/4k3/4q3/4Q3/4K3/6P1/7N b - - 0 1")]
    /// <summary>
    /// 8   . . . . k . . .
    /// 7   . p . . . . . .
    /// 6   . . p . . . . .
    /// 5   . . . q . . . .
    /// 4   . . . Q . . . .
    /// 3   . . . . . P . .
    /// 2   . . . . . . P .
    /// 1   . . . . K . . .
    ///     a b c d e f g h
    /// </summary>
    [TestCase("4k3/1p6/2p5/3q4/3Q4/5P2/6P1/4K3 w - - 0 1")]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("3k4/1p6/2p5/4q3/4Q3/5P2/6P1/3K4 b - - 0 1")]
    /// <summary>
    /// 8   n . . . k . . .
    /// 7   . . . . . . . .
    /// 6   . . p . . . . .
    /// 5   . r . q . . . R
    /// 4   . . . Q . . . .
    /// 3   . . . . . P . .
    /// 2   . . . . . . . .
    /// 1   . . . . K . . N
    ///     a b c d e f g h
    /// </summary>
    [TestCase("2n1kn2/4n3/2p5/1r1q3R/3Q4/5P2/6NN/7K w - - 0 1")]
    /// <summary>
    /// Previous one mirrored
    /// </summary>
    [TestCase("n7/k7/2p5/4q3/r3Q1R1/5P2/8/3K3N b - - 0 1")]
    public void StaticEvaluation_QueenMobility(string fen)
    {
        Position position = new Position(fen);
        int evaluation = AdditionalPieceEvaluation(position, Piece.Q)
            - AdditionalPieceEvaluation(position, Piece.q);

        Bitboard whitePawnAttacks = position.PieceBitboards[(int)Piece.P].ShiftUpRight() | position.PieceBitboards[(int)Piece.P].ShiftUpLeft();
        Bitboard blackPawnAttacks = position.PieceBitboards[(int)Piece.p].ShiftDownRight() | position.PieceBitboards[(int)Piece.p].ShiftDownLeft();

        var whiteQueenAttacks = Attacks.QueenAttacks(position.PieceBitboards[(int)Piece.Q].GetLS1BIndex(), position.OccupancyBitboards[(int)Side.Both]);
        var blackQueenAttacks = Attacks.QueenAttacks(position.PieceBitboards[(int)Piece.q].GetLS1BIndex(), position.OccupancyBitboards[(int)Side.Both]);

        var whiteMobility =
            (whiteQueenAttacks
                & (~(position.PieceBitboards[(int)Piece.P] | blackPawnAttacks)))
            .CountBits();

        var blackMobility =
            (blackQueenAttacks
                & (~(position.PieceBitboards[(int)Piece.p] | whitePawnAttacks)))
            .CountBits();

        var whiteKingRing = KingRing[position.BlackKingSquare];
        var blackKingRing = KingRing[position.WhiteKingSquare];

        var whiteKingRingAttacksCount = (whiteQueenAttacks & whiteKingRing).CountBits();
        var blackKingRingAttacksCount = (blackQueenAttacks & blackKingRing).CountBits();

        var expectedEvaluation = QueenMobilityBonus[whiteMobility] - QueenMobilityBonus[blackMobility]
            + (QueenKingRingAttacksBonus * (whiteKingRingAttacksCount - blackKingRingAttacksCount));

        Assert.AreEqual(UnpackMG(expectedEvaluation), evaluation);
    }

    /// <summary>
    /// https://github.com/lynx-chess/Lynx/pull/510
    /// </summary>
    [TestCase("QQQQQQQQ/QQQQQQQQ/QQQQQQQQ/QQQQQQQQ/QQQQQQQQ/QQQQQQQQ/QPPPPPPP/K6k b - - 0 1", MinStaticEval, IgnoreReason = "Packed eval reduces max eval to a short, so over Short.MaxValue it overflows and produces unexpected results")]
    [TestCase("QQQQQQQQ/QQQQQQQQ/QQQQQQQQ/QQQQQQQQ/QQQQQQQQ/QQQQQQQQ/QPPPPPPP/K5k1 w - - 0 1", MaxStaticEval, IgnoreReason = "Packed eval reduces max eval to a short, so over Short.MaxValue it overflows and produces unexpected results")]
    [TestCase("8/QQQQQQ1/QQQQQQQQ/QQQQQQQQ/QQQQQQQQ/QQQQQQQQ/QQ6/K6k b - - 0 1", MinStaticEval, IgnoreReason = "It's just a pain to maintain this with bucketed PSQT tuning")]
    [TestCase("8/QQQQQQ1/QQQQQQQQ/QQQQQQQQ/QQQQQQQQ/QQQQQQQQ/QQ6/K5k1 w - - 0 1", MaxStaticEval, IgnoreReason = "It's just a pain to maintain this with bucketed PSQT tuning")]
    public void StaticEvaluation_Clamp(string fen, int expectedStaticEvaluation)
    {
        var position = new Position(fen);

        Assert.AreEqual(expectedStaticEvaluation, position.StaticEvaluation().Score);
    }

    [TestCase("k7/8/8/3K4/8/8/8/8 w - - 0 1", true, "K vs k")]
    [TestCase("8/8/8/8/3k4/8/8/K7 w - - 0 1", true, "K vs k")]
    public void StaticEvaluation_PawnlessEndgames_KingVsKing(string fen, bool isDrawExpected, string _)
    {
        EvaluateDrawOrNotDraw(fen, isDrawExpected, 0);
    }

    [TestCase("1k6/8/8/8/8/8/1B6/1K6 w - - 0 1", true, 1, "B")]
    [TestCase("1k6/1b6/8/8/8/8/8/1K6 w - - 0 1", true, 1, "b")]
    [TestCase("1k6/8/8/8/8/8/1N6/1K6 w - - 0 1", true, 1, "N")]
    [TestCase("1k6/1n6/8/8/8/8/8/1K6 w - - 0 1", true, 1, "n")]
    [TestCase("2k5/8/8/8/8/8/1R6/1K6 w - - 0 1", false, 2, "R")]
    [TestCase("rk6/8/8/8/8/8/8/1K6 w - - 0 1", false, 2, "r")]
    [TestCase("2k5/8/8/8/8/8/1Q6/1K6 w - - 0 1", false, 4, "Q")]
    [TestCase("qk6/8/8/8/8/8/8/1K6 w - - 0 1", false, 4, "q")]
    public void StaticEvaluation_PawnlessEndgames_SinglePiece(string fen, bool isDrawExpected, int expectedPhase, string _)
    {
        EvaluateDrawOrNotDraw(fen, isDrawExpected, expectedPhase);
    }

    [TestCase("1k6/n7/8/8/8/8/N7/1K6 w - - 0 1", true, "N vs n")]
    [TestCase("1k6/b7/8/8/8/8/B7/1K6 w - - 0 1", true, "B vs b")]
    [TestCase("1k6/n7/8/8/8/8/B7/1K6 w - - 0 1", true, "B vs n")]
    [TestCase("1k6/b7/8/8/8/8/N7/1K6 w - - 0 1", true, "N vs b")]
    [TestCase("1k6/8/8/8/8/8/NB6/1K6 w - - 0 1", false, "BN")]
    [TestCase("1k6/8/8/8/8/8/BB6/1K6 w - - 0 1", false, "BB")]
    [TestCase("1k6/bb6/8/8/8/8/8/1K6 w - - 0 1", false, "bb")]
    [TestCase("1k6/bn6/8/8/8/8/8/1K6 w - - 0 1", false, "bn")]
    [TestCase("1k6/8/8/8/8/8/NN6/1K6 w - - 0 1", true, "NN")]
    [TestCase("1k6/nn6/8/8/8/8/8/1K6 w - - 0 1", true, "nn")]
    public void StaticEvaluation_PawnlessEndgames_TwoMinorPieces(string fen, bool isDrawExpected, string _)
    {
        EvaluateDrawOrNotDraw(fen, isDrawExpected, 2);
    }

    [TestCase("8/8/3kb3/8/8/2NN4/3K4/8 w - - 0 1", true, "NN vs b")]
    [TestCase("8/8/3knn2/8/8/3B4/3K4/8 w - - 0 1", true, "B vs nn")]
    [TestCase("8/8/3kn3/8/8/2NN4/3K4/8 w - - 0 1", true, "NN vs n")]
    [TestCase("8/8/3knn2/8/8/3N4/3K4/8 w - - 0 1", true, "N vs nn")]
    public void StaticEvaluation_PawnlessEndgames_TwoMinorPiecesVsOne(string fen, bool isDrawExpected, string _)
    {
        EvaluateDrawOrNotDraw(fen, isDrawExpected, 3);
    }

    [TestCase(0, 0)]
    [TestCase(0, 100)]
    [TestCase(100, 100)]
    [TestCase(100, 200)]
    public void TaperedEvaluation(int mg, int eg)
    {
        Assert.AreEqual(mg, Position.TaperedEvaluation(Pack((short)mg, (short)eg), 24));
        Assert.AreEqual(eg, Position.TaperedEvaluation(Pack((short)mg, (short)eg), 0));
    }

    [Test]
    public void ScaleEvalWith50MovesDrawDistance()
    {
        const string queenVsRookPosition = "8/4k3/4r3/3Q4/3K4/8/8/8 w - - 0 1";

        var position = new Position(queenVsRookPosition);

        Assert.Greater(position.StaticEvaluation(0), position.StaticEvaluation(10));
        Assert.AreEqual((int)(0.5 * position.StaticEvaluation(0).Score), position.StaticEvaluation(100).Score);
        Assert.AreEqual((int)(0.75 * position.StaticEvaluation(0).Score), position.StaticEvaluation(50).Score);
    }

    [Test]
    public void FreeAndNonAttackedSquares()
    {
        /// <summary>
        /// 8   0 0 0 0 0 0 0 0
        /// 7   0 0 0 0 0 0 0 0
        /// 6   0 0 0 0 0 0 0 0
        /// 5   0 0 0 0 0 0 0 0
        /// 4   0 0 0 0 0 0 0 0
        /// 3   0 0 0 0 0 0 0 0
        /// 2   0 0 0 0 0 0 0 0
        /// 1   0 0 0 0 0 1 1 0
        ///     a b c d e f g h
        /// </summary>
        const Bitboard WhiteShortCastleFreeSquares = 0x6000000000000000;

        /// <summary>
        /// 8   0 0 0 0 0 0 0 0
        /// 7   0 0 0 0 0 0 0 0
        /// 6   0 0 0 0 0 0 0 0
        /// 5   0 0 0 0 0 0 0 0
        /// 4   0 0 0 0 0 0 0 0
        /// 3   0 0 0 0 0 0 0 0
        /// 2   0 0 0 0 0 0 0 0
        /// 1   0 1 1 1 0 0 0 0
        ///     a b c d e f g h
        /// </summary>
        const Bitboard WhiteLongCastleFreeSquares = 0xe00000000000000;

        /// <summary>
        /// 8   0 0 0 0 0 1 1 0
        /// 7   0 0 0 0 0 0 0 0
        /// 6   0 0 0 0 0 0 0 0
        /// 5   0 0 0 0 0 0 0 0
        /// 4   0 0 0 0 0 0 0 0
        /// 3   0 0 0 0 0 0 0 0
        /// 2   0 0 0 0 0 0 0 0
        /// 1   0 0 0 0 0 0 0 0
        ///     a b c d e f g h
        /// </summary>
        const Bitboard BlackShortCastleFreeSquares = 0x60;

        /// <summary>
        /// 8   0 1 1 1 0 0 0 0
        /// 7   0 0 0 0 0 0 0 0
        /// 6   0 0 0 0 0 0 0 0
        /// 5   0 0 0 0 0 0 0 0
        /// 4   0 0 0 0 0 0 0 0
        /// 3   0 0 0 0 0 0 0 0
        /// 2   0 0 0 0 0 0 0 0
        /// 1   0 0 0 0 0 0 0 0
        ///     a b c d e f g h
        /// </summary>
        const Bitboard BlackLongCastleFreeSquares = 0xe;

        var position = new Position(Constants.InitialPositionFEN);

        Assert.AreEqual(WhiteShortCastleFreeSquares, position.KingsideCastlingFreeSquares[(int)Side.White]);
        Assert.AreEqual(BlackShortCastleFreeSquares, position.KingsideCastlingFreeSquares[(int)Side.Black]);
        Assert.AreEqual(WhiteLongCastleFreeSquares, position.QueensideCastlingFreeSquares[(int)Side.White]);
        Assert.AreEqual(BlackLongCastleFreeSquares, position.QueensideCastlingFreeSquares[(int)Side.Black]);

        var nonAttackedWhiteShortCastleSquares = position.KingsideCastlingFreeSquares[(int)Side.White];
        nonAttackedWhiteShortCastleSquares.SetBit(Constants.InitialWhiteKingSquare);
        nonAttackedWhiteShortCastleSquares.SetBit(Constants.WhiteKingShortCastleSquare);

        var nonAttackedWhiteLongCastleSquares = position.QueensideCastlingFreeSquares[(int)Side.White];
        nonAttackedWhiteLongCastleSquares.PopBit((int)BoardSquare.b1);
        nonAttackedWhiteLongCastleSquares.SetBit(Constants.InitialWhiteKingSquare);
        nonAttackedWhiteLongCastleSquares.SetBit(Constants.WhiteKingLongCastleSquare);

        var nonAttackedBlackShortCastleSquares = position.KingsideCastlingFreeSquares[(int)Side.Black];
        nonAttackedBlackShortCastleSquares.SetBit(Constants.InitialBlackKingSquare);
        nonAttackedBlackShortCastleSquares.SetBit(Constants.BlackKingShortCastleSquare);

        var nonAttackedBlackLongCastleSquares = position.QueensideCastlingFreeSquares[(int)Side.Black];
        nonAttackedBlackLongCastleSquares.PopBit((int)BoardSquare.b8);
        nonAttackedBlackLongCastleSquares.SetBit(Constants.InitialBlackKingSquare);
        nonAttackedBlackLongCastleSquares.SetBit(Constants.BlackKingLongCastleSquare);

        Assert.AreEqual(nonAttackedWhiteShortCastleSquares, position.KingsideCastlingNonAttackedSquares[(int)Side.White]);
        Assert.AreEqual(nonAttackedWhiteLongCastleSquares, position.QueensideCastlingNonAttackedSquares[(int)Side.White]);
        Assert.AreEqual(nonAttackedBlackShortCastleSquares, position.KingsideCastlingNonAttackedSquares[(int)Side.Black]);
        Assert.AreEqual(nonAttackedBlackLongCastleSquares, position.QueensideCastlingNonAttackedSquares[(int)Side.Black]);
    }

    [TestCase("8/8/8/3b4/8/8/p2k4/K7 b - - 0 1", true)]
    [TestCase("8/p7/8/3b4/8/8/3k4/K7 b - - 0 11", true)]
    [TestCase("8/p7/8/3b4/8/8/p2k4/K7 b - - 0 1", true)]
    [TestCase("8/p7/8/8/8/8/1K1kb3/8 b - - 0 1", true)]
    [TestCase("8/p7/8/8/8/8/K2kb3/8 b - - 0 1", true)]
    [TestCase("8/p7/8/8/8/8/3kb3/1K6 b - - 0 1", true)]
    [TestCase("8/p7/p7/p7/p7/p2b4/p2k4/K7 b - - 0 1", true)]
    [TestCase("8/p7/8/8/8/4b3/3k4/K7 b - - 0 1", false)]

    [TestCase("8/7p/8/8/8/2b5/3k4/7K b - - 0 1", true)]
    [TestCase("8/7p/8/8/8/2b5/3k4/6K1 b - - 0 1", true)]
    [TestCase("8/7p/8/8/8/2b5/3k2K1/8 b - - 0 1", true)]
    [TestCase("8/7p/7p/7p/7p/2b4p/3k3p/7K b - - 0 1", true)]
    [TestCase("8/7p/8/8/8/3b4/3k4/7K b - - 0 1", false)]

    [TestCase("k7/8/PK6/2B5/8/8/8/8 w - - 0 1", true)]
    [TestCase("8/k7/8/3K4/7B/8/P7/8 w - - 0 1", true)]
    [TestCase("8/1k6/8/3K4/7B/8/P7/8 w - - 0 1", true)]
    [TestCase("1k6/8/8/3K4/7B/8/P7/8 w - - 0 1", true)]
    [TestCase("k7/8/PK6/P1B5/P7/P7/P7/8 w - - 0 1", true)]
    [TestCase("k7/8/1K6/8/2B5/8/P7/8 w - - 0 1", false)]

    [TestCase("7k/8/6KP/8/4B3/8/8/8 w - - 0 1", true)]
    [TestCase("8/7k/8/5K2/4B3/8/7P/8 w - - 0 1", true)]
    [TestCase("8/6k1/8/5K2/4B3/8/7P/8 w - - 0 1", true)]
    [TestCase("6k1/8/8/5K2/4B3/8/7P/8 w - - 0 1", true)]
    [TestCase("7k/7P/8/5K1P/7P/7P/4B2P/8 w - - 0 1", true)]
    [TestCase("7k/8/8/5K2/8/4B3/7P/8 w - - 0 1", false)]

    public void IsBishopPawnDraw(string fen, bool isDraw)
    {
        var position = new Position(fen);

        var winnigSideOffset = PieceOffset((int)position.Side);
        Assert.AreEqual(isDraw, position.IsBishopPawnDraw(winnigSideOffset));
    }

    [TestCase("1k6/8/K7/8/8/2B5/P7/8 w - - 0 48", true)]
    [TestCase("1k6/8/1K6/8/8/2B5/P7/8 w - - 0 48", true)]
    [TestCase("1k6/8/2K5/8/8/2B5/P7/8 w - - 0 48", true, Description = "Attacking king in backrank, defending king in front of the attacking one")]

    [TestCase("3k4/8/8/8/K7/2B5/P7/8 w - - 0 48", true)]
    [TestCase("3k4/8/8/8/4K3/2B5/P7/8 w - - 0 48", true)]
    [TestCase("3k4/8/1K6/8/8/2B5/P7/8 w - - 0 48", false)]
    [TestCase("3k4/8/K7/8/8/2B5/P7/8 w - - 0 48", false)]

    [TestCase("2K5/8/2k5/8/8/2B5/P7/8 w - - 0 48", false, Description = "Attacking king behind defending king, same distance, attacking to move")]
    [TestCase("2K5/8/k7/8/8/2B5/P7/8 w - - 0 48", false, Description = "Attacking king behind defending king, same distance, attacking to move")]
    [TestCase("3K4/8/8/k7/8/8/PB6/8 w - - 0 48", false, Description = "Attacking king behind defending king, same distance, attacking to move")]

    [TestCase("2K5/8/2k5/8/8/2B5/P7/8 b - - 0 48", false, Description = "Attacking king behind defending king, same distance, defending to move")]
    [TestCase("2K5/8/1k6/8/8/2B5/P7/8 b - - 0 48", true, Description = "Attacking king behind defending king, same distance, defending to move", IgnoreReason = "False negative, so acceptable")]
    [TestCase("2K5/8/k7/8/8/2B5/P7/8 b - - 0 48", true, Description = "Attacking king behind defending king, same distance, defending to move", IgnoreReason = "False negative, so acceptable")]
    [TestCase("3K4/8/8/k7/8/8/PB6/8 b - - 0 48", true, Description = "Attacking king behind defending king, same distance, defending to move")]

    [TestCase("3K4/8/2k5/8/8/2B5/P7/8 b - - 0 48", true, Description = "Def distance < attacking distance, defending in diagonal, defending to move")]
    [TestCase("4K3/8/5k2/8/8/8/6BP/8 b - - 0 48", true, Description = "Def distance < attacking distance, defending in diagonal, defending to move")]

    [TestCase("4K3/8/8/3k4/8/2B5/P7/8 b - - 0 48", true, Description = "Def distance < attacking distance, defending in diagonal, defending to move", IgnoreReason = "False negative, so acceptable")]

    // Tricky ones
    [TestCase("2K5/8/1k6/8/8/2B5/P7/8 w - - 0 48", false, Description = "Attacking king behind defending king, same distance, attacking to move")]
    [TestCase("3K4/8/2k5/8/8/2B5/P7/8 w - - 0 48", false, Description = "Def distance < attacking distance, defending in diagonal, attacking to move")]
    [TestCase("4K3/8/8/3k4/8/2B5/P7/8 w - - 0 48", false, Description = "Def distance < attacking distance, defending in diagonal, attacking to move")]
    [TestCase("4K3/8/5k2/8/8/8/6BP/8 w - - 0 48", false, Description = "Def distance < attacking distance, defending in diagonal, defending to move")]
    [TestCase("8/pb6/8/8/8/2K5/8/3k4 w - - 0 48", true, Description = "Def distance < attacking distance, defending in diagonal, defending to move")]

    [TestCase("8/pb6/8/8/8/2K5/8/2k5 w - - 0 48", false, Description = "Attacking king in backrank, defending king in front of the attacking one")]
    [TestCase("8/pb6/8/8/8/2K5/8/2k5 b - - 0 48", false, Description = "Attacking king in backrank, defending king in front of the attacking one")]

    [TestCase("3k4/8/P2K4/8/8/8/8/B7 w - - 0 1", false, Description = "Pawn promotes and defending king is too far")]
    [TestCase("4k3/8/4K3/P7/8/8/8/B7 w - - 0 1", false, Description = "Pawn promotes and defending king is too far")]
    [TestCase("4k3/8/4K3/P7/8/8/8/B7 b - - 0 1", false, Description = "Pawn promotes and defending king is too far")]
    [TestCase("5k2/8/5K2/8/P7/8/8/B7 w - - 0 1", false, Description = "Pawn promotes and is blocked by attacking king, even if same distance")]
    [TestCase("5k2/8/5K2/8/P7/8/8/B7 b - - 0 1", true, Description = "King makes it, miraculously", IgnoreReason = "False negative, so acceptable")]
    [TestCase("6k1/8/6K1/8/P7/8/8/B7 b - - 0 1", false, Description = "Pawn promotes and is blocked by attacking king, even if same distance")]
    [TestCase("6k1/8/6K1/8/8/P7/8/B7 w - - 0 1", false, Description = "Pawn promotes and is blocked by attacking king, even if same distance")]
    [TestCase("6k1/8/6K1/8/8/P7/8/B7 b - - 0 1", true, Description = "King makes it, miraculously", IgnoreReason = "False negative, so acceptable")]

    [TestCase("8/P7/K1k5/8/8/8/8/B7 b - - 0 1", false, Description = "Pawn promotes and is blocked by attacking king, even if same distance")]
    [TestCase("2k5/P7/K7/8/8/8/8/B7 b - - 0 1", false, Description = "Pawn promotes and is blocked by attacking king, even if same distance")]
    [TestCase("2k5/P7/1K6/8/8/8/8/B7 b - - 0 1", false, Description = "Pawn promotes and is blocked by attacking king, even if same distance")]
    [TestCase("2k5/P7/2K5/8/8/8/8/B7 b - - 0 1", false, Description = "Pawn promotes and is blocked by attacking king, even if same distance")]

    [TestCase("2k5/8/P1K5/8/5B2/8/8/8 b - - 0 1", false, Description = "Bishop blocks king from reaching the corner")]
    [TestCase("2k5/8/2K5/8/5B2/8/P7/8 b - - 0 1", false, Description = "Bishop blocks king from reaching the corner")]
    [TestCase("2k5/8/2K5/4B3/8/8/P7/8 b - - 0 1", false, Description = "Bishop blocks king from reaching the corner")]
    [TestCase("4k3/8/4K3/6B1/8/8/P7/8 b - - 0 1", false, Description = "Bishop blocks king from reaching the corner", IgnoreReason = "FP, this is where I gave up")]
    public void IsBishopPawnDraw_Distance(string fen, bool isDraw)
    {
        var position = new Position(fen);

        var winningSideOffset = PieceOffset((int)(position.PieceBitboards[(int)Piece.P] != 0 ? Side.White : Side.Black));
        Assert.AreEqual(isDraw, IsBishopPawnDraw(position, winningSideOffset));

        static bool IsBishopPawnDraw(Position position, int winningSideOffset)
        {
            var pawns = position.PieceBitboards[(int)Piece.P + winningSideOffset];

            bool hasAFilePawn = (pawns & Constants.AFile) != 0;
            bool hasHFilePawn = (pawns & Constants.HFile) != 0;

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

            var bishopSquare = position.PieceBitboards[(int)Piece.B + winningSideOffset].GetLS1BIndex();
            if (BoardSquareExtensions.SameColor(bishopSquare, promotionCornerSquare))
            {
                return false;
            }

            var attackingKing = position.PieceBitboards[(int)Piece.K + winningSideOffset].GetLS1BIndex();
            var defendingKing = position.PieceBitboards[(int)Piece.k - winningSideOffset].GetLS1BIndex();

            pawns = pawns.WithoutLS1B(out var pawnSquare);
            var closerPawnCornerDistance = Math.Abs(promotionCornerSquare - pawnSquare) >> 3;  // /8

            // Normally this won't be executed, since only one pawn is the typical case
            while (pawns != 0)
            {
                pawns = pawns.WithoutLS1B(out var loopPawnSquare);

                var promotionDistance = Math.Abs(promotionCornerSquare - loopPawnSquare) >> 3;  // /8
                if (promotionDistance < closerPawnCornerDistance)
                {
                    closerPawnCornerDistance = promotionDistance;
                }
            }

            var attackingKingCornerDistance = Constants.ChebyshevDistance[promotionCornerSquare][attackingKing];

            // The are two cases when the defending king can't reduce the distance to the corner:
            // - If the attacking one is in the middle, and therefore their difference is at least 2 distance squares - not a concern
            // - If the pawn is in 7th rank and blocks the defending king from approaching the corner - we don't use this for comparing defending and attacking conditions
            int oneIfDefendingSideToMove = (int)position.Side ^ inverseWinningSide ^ 1;

            var defendingKingCornerDistance = Constants.ChebyshevDistance[promotionCornerSquare][defendingKing];

            return
                defendingKingCornerDistance <= 1
                || (closerPawnCornerDistance > defendingKingCornerDistance        // Avoids bishop + king blocking, i.e. 2k5/P7/2K5/8/8/8/8/B7 b - - 0 1, 4k3/8/4K3/P7/8/8/8/B7 b - - 0 1
                    && attackingKingCornerDistance > 2  // Avoids bishop blocking, i.e. 2k5/8/2K5/8/5B2/8/P7/8 b - - 0 1
                    && defendingKingCornerDistance - oneIfDefendingSideToMove < attackingKingCornerDistance
                    && Constants.ManhattanDistance[promotionCornerSquare][defendingKing] - (2 * oneIfDefendingSideToMove) < Constants.ManhattanDistance[promotionCornerSquare][attackingKing]);     // Avoids king diagonal blocking, i.e. 3K4/8/2k5/8/8/2B5/P7/8 w - - 0 48
        }
    }

    private static int AdditionalPieceEvaluation(Position position, Piece piece)
    {
        var whiteKing = position.PieceBitboards[(int)Piece.K].GetLS1BIndex();
        var blackKing = position.PieceBitboards[(int)Piece.k].GetLS1BIndex();

        var sameSideKingSquare = piece <= Piece.K
            ? whiteKing
            : blackKing;

        var oppositeSideKingSquare = piece <= Piece.K
            ? blackKing
            : whiteKing;

        Bitboard whitePawnAttacks = position.PieceBitboards[(int)Piece.P].ShiftUpRight() | position.PieceBitboards[(int)Piece.P].ShiftUpLeft();
        Bitboard blackPawnAttacks = position.PieceBitboards[(int)Piece.p].ShiftDownRight() | position.PieceBitboards[(int)Piece.p].ShiftDownLeft();

        var oppositeSidePawnAttacks = piece <= Piece.K
            ? blackPawnAttacks
            : whitePawnAttacks;

        var pieceSide = (int)piece <= (int)Piece.K
            ? (int)Side.White
            : (int)Side.Black;

        var bitboard = position.PieceBitboards[(int)piece];
        int eval = 0;

        Span<Bitboard> buffer = stackalloc Bitboard[EvaluationContext.RequiredBufferSize];
        var evaluationContext = new EvaluationContext(buffer);

        while (!bitboard.Empty())
        {
            var pieceSquareIndex = bitboard.GetLS1BIndex();
            bitboard.ResetLS1B();
            eval += UnpackMG(AdditionalPieceEvaluation(position, ref evaluationContext, 0, 0, pieceSquareIndex, (int)piece, pieceSide, sameSideKingSquare, oppositeSideKingSquare, oppositeSidePawnAttacks));
        }

        return eval;

        static int AdditionalPieceEvaluation(Position position, ref EvaluationContext evaluationContext, int bucket, int oppositeSideBucket, int pieceSquareIndex, int pieceIndex, int pieceSide, int sameSideKingSquare, int oppositeSideKingSquare, Bitboard enemyPawnAttacks)
        {
            Assert.AreNotEqual(pieceIndex, (int)Piece.K);
            Assert.AreNotEqual(pieceIndex, (int)Piece.k);

            return pieceIndex switch
            {
                (int)Piece.P or (int)Piece.p => position.PawnAdditionalEvaluation(ref evaluationContext, bucket, oppositeSideBucket, pieceSquareIndex, pieceIndex, sameSideKingSquare, oppositeSideKingSquare),
                (int)Piece.R or (int)Piece.r => position.RookAdditionalEvaluation(ref evaluationContext, pieceSquareIndex, bucket, oppositeSideBucket, pieceIndex, pieceSide, enemyPawnAttacks, oppositeSideKingSquare),
                (int)Piece.B or (int)Piece.b => position.BishopAdditionalEvaluation(ref evaluationContext, pieceSquareIndex, pieceIndex, pieceSide, enemyPawnAttacks, oppositeSideKingSquare),
                (int)Piece.N or (int)Piece.n => position.KnightAdditionalEvaluation(ref evaluationContext, pieceSquareIndex, pieceIndex, pieceSide, enemyPawnAttacks, oppositeSideKingSquare),
                (int)Piece.Q or (int)Piece.q => position.QueenAdditionalEvaluation(ref evaluationContext, pieceSquareIndex, pieceIndex, pieceSide, enemyPawnAttacks, oppositeSideKingSquare),
                _ => throw new(("Unexpected piece index: " + pieceIndex).ToString())
            };
        }
    }

    private static int AdditionalKingEvaluation(Position position, Piece piece)
    {
        for (int pieceIndex = (int)Piece.P; pieceIndex <= (int)Piece.k; ++pieceIndex)
        {
            var bb = position.PieceBitboards[pieceIndex];

            while (bb != default)
            {
                bb.ResetLS1B();
            }
        }

        Bitboard whitePawnAttacks = position.PieceBitboards[(int)Piece.P].ShiftUpRight() | position.PieceBitboards[(int)Piece.P].ShiftUpLeft();
        Bitboard blackPawnAttacks = position.PieceBitboards[(int)Piece.p].ShiftDownRight() | position.PieceBitboards[(int)Piece.p].ShiftDownLeft();

        var bitboard = position.PieceBitboards[(int)piece].GetLS1BIndex();

        return UnpackEG(piece == Piece.K
            ? position.KingAdditionalEvaluation(bitboard, 0, (int)Side.White, blackPawnAttacks)
            : position.KingAdditionalEvaluation(bitboard, 0, (int)Side.Black, whitePawnAttacks));
    }

    private static void EvaluateDrawOrNotDraw(string fen, bool isDrawExpected, int expectedPhase)
    {
        var position = new Position(fen);
        var (score, phase) = position.StaticEvaluation();

        Assert.AreEqual(expectedPhase, phase);

        if (isDrawExpected)
        {
            Assert.AreEqual(DrawScore, score);
        }
        else
        {
            Assert.AreNotEqual(DrawScore, score);
        }
    }

    [Test]
    public void CountPieces()
    {
        foreach(var fen in Engine._benchmarkFens)
        {
            var position = new Position(fen);

            var pieceCount = new ReadOnlySpan<Bitboard>(position.PieceBitboards, Position.PieceBitboardsLength).ToArray().Sum(b => b.CountBits());
            Assert.AreEqual(pieceCount, position.CountPieces());
        }
    }
}
