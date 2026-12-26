#if !LYNX_MONO
using System.Numerics;
#endif
using System.Runtime.CompilerServices;

#pragma warning disable S4136

namespace Lynx.Model;

public static class BitboardExtensions
{
    public static Bitboard Initialize(params ReadOnlySpan<BoardSquare> occupiedSquares)
    {
#pragma warning disable S3353 // Unchanged local variables should be "const" - FP https://community.sonarsource.com/t/fp-s3353-value-modified-in-ref-extension-method/132389
        Bitboard board = default;
#pragma warning restore S3353 // Unchanged local variables should be "const"

        foreach (var square in occupiedSquares)
        {
            board.SetBit((int)square);
        }

        return board;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Empty(this Bitboard board) => board == default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool NotEmpty(this Bitboard board) => board != default;

    internal static void Clear(this ref Bitboard board) => board = default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool GetBit(this Bitboard board, int squareIndex)
    {
        return (board & (1UL << squareIndex)).NotEmpty();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard SetBit(this ref Bitboard board, int square)
    {
        return board |= (1UL << square);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard PopBit(this ref Bitboard board, int square)
    {
        return board &= ~(1UL << square);
    }

    /// <summary>
    /// https://www.chessprogramming.org/Population_Count#Single_Populated_Bitboards
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsSinglePopulated(this Bitboard board)
    {
        return board.NotEmpty() && WithoutLS1B(board).Empty();
    }

    /// <summary>
    /// https://github.com/SebLague/Chess-Challenge/blob/4ef9025ebf5f3386e416ce8244bbdf3fc488f95b/Chess-Challenge/src/Framework/Chess/Move%20Generation/Bitboards/BitboardUtility.cs#L32
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ToggleBit(this ref Bitboard bitboard, int squareIndex)
    {
        bitboard ^= 1ul << squareIndex;
    }

    /// <summary>
    /// https://github.com/SebLague/Chess-Challenge/blob/4ef9025ebf5f3386e416ce8244bbdf3fc488f95b/Chess-Challenge/src/Framework/Chess/Move%20Generation/Bitboards/BitboardUtility.cs#L37
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ToggleBits(this ref Bitboard bitboard, int squareA, int squareB)
    {
        bitboard ^= (1ul << squareA | 1ul << squareB);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong LSB(this Bitboard board)
    {
        if (System.Runtime.Intrinsics.X86.Bmi1.IsSupported)
        {
            return System.Runtime.Intrinsics.X86.Bmi1.X64.ExtractLowestSetBit(board);
        }

        return board & (~board + 1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard ShiftUp(this Bitboard board)
    {
        return board >> 8;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard ShiftDown(this Bitboard board)
    {
        return board << 8;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard ShiftLeft(this Bitboard board)
    {
        return (board >> 1) & Constants.NotHFile;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard ShiftRight(this Bitboard board)
    {
        return (board << 1) & Constants.NotAFile;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard ShiftUpRight(this Bitboard board)
    {
        return board.ShiftUp().ShiftRight();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard ShiftUpLeft(this Bitboard board)
    {
        return board.ShiftUp().ShiftLeft();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard ShiftUpRightAndLeft(this Bitboard board)
    {
        var up = board.ShiftUp();

        return up.ShiftRight() | up.ShiftLeft();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard ShiftDownRight(this Bitboard board)
    {
        return board.ShiftDown().ShiftRight();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard ShiftDownLeft(this Bitboard board)
    {
        return board.ShiftDown().ShiftLeft();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard ShiftDownRightAndLeft(this Bitboard board)
    {
        var down = board.ShiftDown();

        return down.ShiftRight() | down.ShiftLeft();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard PawnPush(this Bitboard board, Side side)
    {
        return side == Side.White
            ? board.ShiftUp()
            : board.ShiftDown();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard PawnAttacks(this Bitboard board, Side side)
    {
        return side == Side.White
            ? board.ShiftUpRightAndLeft()
            : board.ShiftDownRightAndLeft();
    }

    /// <summary>
    /// Sets all the squares above the ones in <paramref name="board"/>
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard FillUp(this Bitboard board)
    {
        board |= board >> 8;
        board |= board >> 16;

        return board | (board >> 32);
    }

    /// <summary>
    /// Sets all the squares below the ones in <paramref name="board"/>
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard FillDown(this Bitboard board)
    {
        board |= board << 8;
        board |= board << 16;

        return board | (board << 32);
    }

    #region Static methods

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int SquareIndex(int rank, int file)
    {
        return (rank * 8) + file;
    }

    /// <summary>
    /// Assumes that <paramref name="board"/> != default
    /// https://www.chessprogramming.org/General_Setwise_Operations#Separation.
    /// Cannot use (Board & -Board) - 1 due to limitation applying unary - to ulong.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetLS1BIndex(this Bitboard board)
    {
        Utils.Assert(board.NotEmpty());

#if !LYNX_MONO
        return BitOperations.TrailingZeroCount(board);
#else
        // Mono has no TrailingZeroCount intrinsic on ppc64/s390x, and its software fallback calls a De Bruijn lookup table getter that Mono doesn't inline
        // Invoking CountBits is significantly faster than that (#2943)
        return CountBits(~board & (board - 1));
#endif
    }

    /// <summary>
    /// Assumes that <paramref name="board"/> != default
    /// https://www.chessprogramming.org/General_Setwise_Operations#Separation.
    /// Cannot use (Board & -Board) - 1 due to limitation applying unary - to ulong.
    /// https://www.chessprogramming.org/General_Setwise_Operations#LS1BReset
    /// </summary>
    /// <returns>Bitboard</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard WithoutLS1B(this Bitboard board, out int index)
    {
#if !LYNX_MONO
        index = BitOperations.TrailingZeroCount(board);
#else
        // Mono has no TrailingZeroCount intrinsic on ppc64/s390x, and its software fallback calls a De Bruijn lookup table getter that Mono doesn't inline
        // Invoking CountBits is significantly faster than that (#2943)
        index = CountBits(~board & (board - 1));
#endif

        return board & (board - 1);
    }

    /// <summary>
    /// https://www.chessprogramming.org/General_Setwise_Operations#LS1BReset
    /// </summary>
    /// <returns>Bitboard</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Bitboard WithoutLS1B(this Bitboard board)
    {
        return board & (board - 1);
    }

    /// <summary>
    /// https://www.chessprogramming.org/General_Setwise_Operations#LS1BReset
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ResetLS1B(this ref Bitboard board)
    {
        board &= (board - 1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int CountBits(this Bitboard board)
    {
#if !LYNX_MONO
        return BitOperations.PopCount(board);
#else
        // Ideally this would be guarded with Popcnt/AdvSimd !IsSupported checks, in case LYNX_MONO is ever used for x64 ir arn64 architectures
        // But in that case Mono still imports the dead branch, affecting the performance there

        // SWAR popcount implementation, see https://www.playingwithpointers.com/blog/swar.html

        const Bitboard k1 = 0x5555555555555555UL;   // 01010101...
        const Bitboard k2 = 0x3333333333333333UL;   // 00110011...
        const Bitboard k4 = 0x0F0F0F0F0F0F0F0FUL;   // 00001111...
        const Bitboard k8 = 0x0101010101010101UL;   // 0000000011111111...

        board -= (board >> 1) & k1;
        board = (board & k2) + ((board >> 2) & k2);

        return (int)((((board + (board >> 4)) & k4) * k8) >> 56);
#endif
    }

    /// <summary>
    /// Extracts the bit that represents each square on a bitboard
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong SquareBit(int boardSquare)
    {
        return 1UL << boardSquare;
    }

    public static ulong MaskBetweenTwoSquaresSameRankInclusive(int start, int end)
    {
#pragma warning disable S3353 // Unchanged local variables should be "const" - FP
        ulong result = 0;
#pragma warning restore S3353 // Unchanged local variables should be "const"

        var min = Math.Min(start, end);
        var limit = Math.Abs(start - end);

        for (int sq = min; sq <= min + limit; ++sq)
        {
            result.SetBit(sq);
        }

        return result;
    }

    public static ulong MaskBetweenTwoSquaresSameRankExclusive(int start, int end)
    {
#pragma warning disable S3353 // Unchanged local variables should be "const" - FP
        ulong result = 0;
#pragma warning restore S3353 // Unchanged local variables should be "const"

        var min = Math.Min(start, end);
        var limit = Math.Abs(start - end);

        for (int sq = min + 1; sq < min + limit; ++sq)
        {
            result.SetBit(sq);
        }

        return result;
    }

    #endregion

#pragma warning disable S106, S2228 // Standard outputs should not be used directly to log anything
    [Obsolete("Test only")]
    internal static void Print(this Bitboard board)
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

                var squareIndex = SquareIndex(rank, file);

                Console.Write($" {(board.GetBit(squareIndex) ? "1" : "0")}");
            }

            Console.WriteLine();
        }

        Console.Write("\n    a b c d e f g h\n");

        Console.WriteLine($"\n    Bitboard: {board} (0x{board:X})");
        Console.WriteLine(separator);
    }
#pragma warning restore S106,S2228 // Standard outputs should not be used directly to log anything
}

#pragma warning restore S4136
