using Lynx.Model;

namespace Lynx.Benchmark;

/// <summary>
/// Helpers for benchmarks whose implementations predate <see cref="Position.PieceTypeBitboards"/> + <see cref="Position.ColorBitboards"/>
/// and still use the old layout: 12 colored piece bitboards (indexed by <see cref="Piece"/>)
/// and 3 occupancy bitboards (indexed by <see cref="Side"/>, <see cref="Side.Both"/> included)
/// </summary>
internal static unsafe class PositionSpanExtensions
{
    public const int LegacyPieceBitboardsLength = Position.PieceCount;

    public const int LegacyOccupancyBitboardsLength = 3;

    /// <summary>
    /// Copy, not a view: writes don't reach <paramref name="position"/>. Allocates, so keep it out of the measured loops
    /// </summary>
    public static Bitboard[] LegacyPieceBitboards(this Position position)
    {
        var pieceBitboards = new Bitboard[LegacyPieceBitboardsLength];

        for (int piece = 0; piece < LegacyPieceBitboardsLength; ++piece)
        {
            pieceBitboards[piece] = position.PieceBitboard(piece);
        }

        return pieceBitboards;
    }

    /// <summary>
    /// Copy, not a view: writes don't reach <paramref name="position"/>. Allocates, so keep it out of the measured loops
    /// </summary>
    public static Bitboard[] LegacyOccupancyBitboards(this Position position) =>
    [
        position.SideOccupancy((int)Side.Black),
        position.SideOccupancy((int)Side.White),
        position.Occupancy
    ];

    public static Span<Bitboard> PieceTypeBitboardsSpan(this Position position) => new(position.PieceTypeBitboards, Position.PieceTypeBitboardsLength);

    public static Span<Bitboard> ColorBitboardsSpan(this Position position) => new(position.ColorBitboards, Position.ColorBitboardsLength);

    public static Span<int> BoardSpan(this Position position) => new(position.Board, Position.BoardLength);
}

/// <summary>
/// A position's bitboards precomputed in the old 12 + 3 layout (see <see cref="PositionSpanExtensions"/>),
/// so that benchmarks don't measure the conversion
/// </summary>
public sealed class LegacyPosition
{
    private readonly string _fen;

    public Side Side { get; }

    public Bitboard[] PieceBitboards { get; }

    public Bitboard[] OccupancyBitboards { get; }

    public LegacyPosition(string fen)
        : this(new Position(fen), dispose: true)
    {
    }

    public LegacyPosition(Position position)
        : this(position, dispose: false)
    {
    }

    private LegacyPosition(Position position, bool dispose)
    {
        _fen = position.FEN();
        Side = position.Side;
        PieceBitboards = position.LegacyPieceBitboards();
        OccupancyBitboards = position.LegacyOccupancyBitboards();

        if (dispose)
        {
            position.Dispose();
        }
    }

    public override string ToString() => _fen;
}

/// <summary>
/// <see cref="FENParser.ParseFEN(ReadOnlySpan{char}, Span{ulong}, Span{ulong}, Span{int})"/> into the old 12 + 3 layout,
/// see <see cref="PositionSpanExtensions"/>
/// </summary>
internal static class LegacyFENParser
{
    public static ParseFENResult ParseFEN(ReadOnlySpan<char> fen, Span<Bitboard> pieceBitboards, Span<Bitboard> occupancyBitboards, Span<int> board)
    {
        var pieceTypeBitboards = new Bitboard[Position.PieceTypeBitboardsLength];
        var colorBitboards = new Bitboard[Position.ColorBitboardsLength];

        var result = FENParser.ParseFEN(fen, pieceTypeBitboards, colorBitboards, board);

        for (int pieceType = 0; pieceType < Position.PieceTypeBitboardsLength; ++pieceType)
        {
            pieceBitboards[pieceType] = pieceTypeBitboards[pieceType] & colorBitboards[(int)Side.White];
            pieceBitboards[pieceType + 6] = pieceTypeBitboards[pieceType] & colorBitboards[(int)Side.Black];
        }

        occupancyBitboards[(int)Side.Black] = colorBitboards[(int)Side.Black];
        occupancyBitboards[(int)Side.White] = colorBitboards[(int)Side.White];
        occupancyBitboards[(int)Side.Both] = colorBitboards[(int)Side.White] | colorBitboards[(int)Side.Black];

        return result;
    }
}
