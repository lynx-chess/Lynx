using NLog;
using System.Runtime.InteropServices;

namespace Lynx;

internal static unsafe class LowAddressMemory
{
    private const nuint BlockSize = 4 * 1024 * 1024;

    private const nuint Alignment = 64;

    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

    private static readonly Lock _lock = new();

    private static readonly byte* _block = AllocateBlock();

    private static nuint _used;

    /// <summary>
    /// Attempts to allocate zeroed memory, aligned to <see cref="Alignment"/>, in the first 2 GB of the address space.
    /// </summary>
    /// <returns>Pointer to the allocated memory, or null if unsupported/not enough space left</returns>
    public static void* Allocate(nuint bytes)
    {
        lock (_lock)
        {
            if (_block is null || bytes > BlockSize - _used)
            {
                return null;
            }

            var pointer = _block + _used;
            _used = Math.Min(BlockSize, (_used + bytes + Alignment - 1) & ~(Alignment - 1));

            return pointer;
        }
    }

    private static byte* AllocateBlock()
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            return null;
        }

        try
        {
            var block = NativeMethods.Mmap(null, BlockSize,
                NativeMethods.PROT_READ | NativeMethods.PROT_WRITE,
                NativeMethods.MAP_PRIVATE | NativeMethods.MAP_ANONYMOUS | NativeMethods.MAP_32BIT,
                -1, 0);

            if ((nint)block != -1)
            {
                return (byte*)block;
            }

            _logger.Info("No memory available in the first 2 GB of the address space, errno: {Errno}", Marshal.GetLastPInvokeError());
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "Error when trying to allocate memory in the first 2 GB of the address space");
        }

        return null;
    }
}
