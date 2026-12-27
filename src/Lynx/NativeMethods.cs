using System.Runtime.InteropServices;

namespace Lynx;

internal static unsafe partial class NativeMethods
{
    public const int MADV_HUGEPAGE = 14;

    public const int PROT_READ = 0x1;
    public const int PROT_WRITE = 0x2;

    public const int MAP_PRIVATE = 0x02;
    public const int MAP_ANONYMOUS = 0x20;

    public const int MAP_32BIT = 0x40;

    [LibraryImport("libc", EntryPoint = "madvise", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Madvise(void* addr, nuint length, int advice);

    [LibraryImport("libc", EntryPoint = "mmap", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial void* Mmap(void* addr, nuint length, int prot, int flags, int fd, nint offset);

#if LYNX_MONO
    // Mono's runtime library keeps CoreCLR's name, so that the host can load it
    [LibraryImport("libcoreclr", EntryPoint = "mono_parse_default_optimizations", StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int MonoParseDefaultOptimizations(string optimizations);

    [LibraryImport("libcoreclr", EntryPoint = "mono_set_defaults")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial void MonoSetDefaults(int verboseLevel, uint optimizations);
#endif
}
