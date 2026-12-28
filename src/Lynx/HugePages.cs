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
}
