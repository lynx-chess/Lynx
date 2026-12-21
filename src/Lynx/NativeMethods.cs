using System.Runtime.InteropServices;

namespace Lynx;

internal static unsafe partial class NativeMethods
{
    public const int MADV_HUGEPAGE = 14;

    [LibraryImport("libc", EntryPoint = "madvise", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Madvise(void* addr, nuint length, int advice);
}
