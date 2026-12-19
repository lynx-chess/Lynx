using System.Runtime.InteropServices;
using NLog;

namespace Lynx;

internal static unsafe class HugePages
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

    /// <summary>
    /// 2 MB
    /// </summary>
    public const nuint Size = 2 * 1024 * 1024;

    /// <summary>
    /// Hints the usage of transparent huge pages. Linux only. To be invoked before touching the memory
    /// </summary>
    /// <param name="address">Needs to be page-aligned</param>
    public static void AdviseHugePages(void* address, nuint length)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        try
        {
            _logger.Info("Requesting huge pages using madvise (address: {Address}, length: {Length}, advice: {Advice})", (ulong)address, length, NativeMethods.MADV_HUGEPAGE);

            if(NativeMethods.Madvise(address, length, NativeMethods.MADV_HUGEPAGE) == 0)
            {
                _logger.Info("Huge pages advised");

            }
            else
            {
                _logger.Info("Failed to advise huge pages, errno: {Errno}", Marshal.GetLastPInvokeError());
            }
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "Error when advising huge pages");
        }
    }

    /// <summary>
    /// Puts [<paramref name="start"/>, <paramref name="end"/>) on transparent huge pages, including memory that has already been written. Linux only.
    /// Range rounded to multiple of 2 MB pages, so the pages at both ends also cover the memory around it, which makes this safe to use only for the managed heap.
    /// </summary>
    public static void AdviseAndCollapseHugePages(nuint start, nuint end)
    {
        if (!OperatingSystem.IsLinux() || end <= start)
        {
            return;
        }

        var alignedStart = start & ~(Size - 1);
        var alignedEnd = (end + Size - 1) & ~(Size - 1);

        var length = alignedEnd - alignedStart;
        AdviseHugePages((void*)alignedStart, length);

        try
        {
            if (NativeMethods.Madvise((void*)alignedStart, length, NativeMethods.MADV_COLLAPSE) == 0)
            {
                _logger.Info("Huge pages collapsed");
            }
            else
            {
                _logger.Info("Huge pages not collapsed, or only partially (expected if part of the range hasn't been written yet), errno: {Errno}", Marshal.GetLastPInvokeError());
            }
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "Error when collapsing huge pages");
        }
    }
}
