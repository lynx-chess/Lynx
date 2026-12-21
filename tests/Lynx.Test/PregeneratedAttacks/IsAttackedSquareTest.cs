using Lynx.Model;
using NUnit.Framework;

namespace Lynx.Test.PregeneratedAttacks;

public unsafe class IsAttackedSquareTest
{
    private const string ValidFEN = "K1k5/8/8/8/8/8/8/8 w - - 0 1";

    [Test]
    public void IsAttackedByBlackPawn()
    {
        var position = new Position(ValidFEN);
        const int square = (int)BoardSquare.e4;

        SetPiece(position, Piece.p,(int)BoardSquare.d3);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        SetPiece(position, Piece.p,(int)BoardSquare.d5);
        Assert.True(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        ClearPiece(position, Piece.p);
    }

    [Test]
    public void IsAttackedByWhitePawn()
    {
        var position = new Position(ValidFEN);
        const int square = (int)BoardSquare.e4;

        SetPiece(position, Piece.P,(int)BoardSquare.d5);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        SetPiece(position, Piece.P,(int)BoardSquare.d3);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.True(position.IsSquareAttacked(square, Side.White));

        ClearPiece(position, Piece.P);
    }

    [Test]
    public void IsAttackedByBlackKnight()
    {
        var position = new Position(ValidFEN);
        const int square = (int)BoardSquare.e4;

        SetPiece(position, Piece.n,(int)BoardSquare.e7);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        SetPiece(position, Piece.n,(int)BoardSquare.f6);
        Assert.True(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        ClearPiece(position, Piece.n);
    }

    [Test]
    public void IsAttackedByWhiteKnight()
    {
        var position = new Position(ValidFEN);

        const int square = (int)BoardSquare.e4;

        SetPiece(position, Piece.N,(int)BoardSquare.d3);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        SetPiece(position, Piece.N,(int)BoardSquare.d2);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.True(position.IsSquareAttacked(square, Side.White));

        ClearPiece(position, Piece.N);
    }

    [Test]
    public void IsAttackedByBlackBishop()
    {
        var position = new Position(ValidFEN);

        const int square = (int)BoardSquare.e5;

        SetPiece(position, Piece.b,(int)BoardSquare.b7);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        SetPiece(position, Piece.b,(int)BoardSquare.b8);
        Assert.True(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        ClearPiece(position, Piece.b);
    }

    [Test]
    public void IsAttackedByWhiteBishop()
    {
        var position = new Position(ValidFEN);
        const int square = (int)BoardSquare.e5;

        SetPiece(position, Piece.B,(int)BoardSquare.a2);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        SetPiece(position, Piece.B,(int)BoardSquare.a1);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.True(position.IsSquareAttacked(square, Side.White));

        ClearPiece(position, Piece.B);
    }

    [Test]
    public void IsAttackedByBlackRook()
    {
        var position = new Position(ValidFEN);
        const int square = (int)BoardSquare.e5;

        SetPiece(position, Piece.r,(int)BoardSquare.d7);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        SetPiece(position, Piece.r,(int)BoardSquare.e8);
        Assert.True(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        ClearPiece(position, Piece.r);
    }

    [Test]
    public void IsAttackedByWhiteRook()
    {
        var position = new Position(ValidFEN);
        const int square = (int)BoardSquare.e5;

        SetPiece(position, Piece.R,(int)BoardSquare.d1);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        SetPiece(position, Piece.R,(int)BoardSquare.e1);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.True(position.IsSquareAttacked(square, Side.White));

        ClearPiece(position, Piece.R);
    }

    [Test]
    public void IsAttackedByBlackQueen()
    {
        var position = new Position(ValidFEN);
        const int square1 = (int)BoardSquare.e5;
        const int square2 = (int)BoardSquare.a5;

        SetPiece(position, Piece.q,(int)BoardSquare.b7);
        SetPiece(position, Piece.q,(int)BoardSquare.d7);
        SetPiece(position, Piece.q,(int)BoardSquare.f7);
        SetPiece(position, Piece.q,(int)BoardSquare.h7);
        SetPiece(position, Piece.q,(int)BoardSquare.b3);
        SetPiece(position, Piece.q,(int)BoardSquare.d3);
        SetPiece(position, Piece.q,(int)BoardSquare.f3);
        SetPiece(position, Piece.q,(int)BoardSquare.h3);
        SetPiece(position, Piece.q,(int)BoardSquare.d1);
        SetPiece(position, Piece.q,(int)BoardSquare.c4);
        SetPiece(position, Piece.q,(int)BoardSquare.g4);
        Assert.False(position.IsSquareAttacked(square1, Side.Black));
        Assert.False(position.IsSquareAttacked(square1, Side.White));
        Assert.False(position.IsSquareAttacked(square2, Side.Black));
        Assert.False(position.IsSquareAttacked(square2, Side.White));

        SetPiece(position, Piece.q,(int)BoardSquare.e1);
        Assert.True(position.IsSquareAttacked(square1, Side.Black));
        Assert.False(position.IsSquareAttacked(square1, Side.White));
        Assert.True(position.IsSquareAttacked(square2, Side.Black));
        Assert.False(position.IsSquareAttacked(square2, Side.White));

        ClearPiece(position, Piece.q);
    }

    [Test]
    public void IsAttackedByWhiteQueen()
    {
        var position = new Position(ValidFEN);
        const int square1 = (int)BoardSquare.e5;
        const int square2 = (int)BoardSquare.a5;

        SetPiece(position, Piece.Q,(int)BoardSquare.b7);
        SetPiece(position, Piece.Q,(int)BoardSquare.d7);
        SetPiece(position, Piece.Q,(int)BoardSquare.f7);
        SetPiece(position, Piece.Q,(int)BoardSquare.h7);
        SetPiece(position, Piece.Q,(int)BoardSquare.b3);
        SetPiece(position, Piece.Q,(int)BoardSquare.d3);
        SetPiece(position, Piece.Q,(int)BoardSquare.f3);
        SetPiece(position, Piece.Q,(int)BoardSquare.h3);
        SetPiece(position, Piece.Q,(int)BoardSquare.d1);
        SetPiece(position, Piece.Q,(int)BoardSquare.c4);
        SetPiece(position, Piece.Q,(int)BoardSquare.g4);
        Assert.False(position.IsSquareAttacked(square1, Side.Black));
        Assert.False(position.IsSquareAttacked(square1, Side.White));
        Assert.False(position.IsSquareAttacked(square2, Side.Black));
        Assert.False(position.IsSquareAttacked(square2, Side.White));

        SetPiece(position, Piece.Q,(int)BoardSquare.e1);
        Assert.True(position.IsSquareAttacked(square1, Side.White));
        Assert.False(position.IsSquareAttacked(square1, Side.Black));
        Assert.True(position.IsSquareAttacked(square2, Side.White));
        Assert.False(position.IsSquareAttacked(square2, Side.Black));

        ClearPiece(position, Piece.Q);
    }

    [Test]
    public void IsAttackedByBlackKing()
    {
        var position = new Position(ValidFEN);
        const int square = (int)BoardSquare.e5;

        ClearPiece(position, Piece.k);
        SetPiece(position, Piece.k,(int)BoardSquare.e3);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        ClearPiece(position, Piece.k);
        SetPiece(position, Piece.k,(int)BoardSquare.e4);
        Assert.True(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        ClearPiece(position, Piece.k);
    }

    [Test]
    public void IsAttackedByWhiteKing()
    {
        var position = new Position(ValidFEN);
        const int square = (int)BoardSquare.e5;

        ClearPiece(position, Piece.K);
        SetPiece(position, Piece.K,(int)BoardSquare.e3);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.False(position.IsSquareAttacked(square, Side.White));

        ClearPiece(position, Piece.k);
        SetPiece(position, Piece.K,(int)BoardSquare.e4);
        Assert.False(position.IsSquareAttacked(square, Side.Black));
        Assert.True(position.IsSquareAttacked(square, Side.White));

        ClearPiece(position, Piece.K);
    }

    /// <summary>
    /// Adds <paramref name="piece"/> to the piece type and color bitboards, not to <see cref="Position.Board"/>
    /// </summary>
    private static void SetPiece(Position position, Piece piece, int square)
    {
        var side = (int)Utils.PieceSide((int)piece);

        position.PieceTypeBitboards[(int)piece - Utils.PieceOffset(side)].SetBit(square);
        position.ColorBitboards[side].SetBit(square);
    }

    /// <summary>
    /// Removes all <paramref name="piece"/>s from the piece type and color bitboards, not from <see cref="Position.Board"/>
    /// </summary>
    private static void ClearPiece(Position position, Piece piece)
    {
        var side = (int)Utils.PieceSide((int)piece);
        var pieces = position.PieceBitboard((int)piece);

        position.PieceTypeBitboards[(int)piece - Utils.PieceOffset(side)] &= ~pieces;
        position.ColorBitboards[side] &= ~pieces;
    }
}
