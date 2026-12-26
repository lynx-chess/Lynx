#if LYNX_MONO

using System.Runtime.InteropServices;

namespace Lynx;

#pragma warning disable S2333 // No need for unsafe - FP
public unsafe static class MonoJitOptions
#pragma warning restore S2333 // No need for unsafe
{
    /// <summary>
    /// Equivalent to MONO_ENV_OPTIONS=-O=<paramref name="optimizations"/> for the methods JIT-compiled after this call,
    /// so it needs to run before any engine code.
    /// Overridable by MONO_ENV_OPTIONS (nothing happens if that env var is set)
    /// </summary>
    /// <returns>Whether the optimizations were applied</returns>
    public static bool TryApply(string optimizations)
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MONO_ENV_OPTIONS")))
        {
            return false;
        }

        try
        {
            // Mono's runtime library keeps CoreCLR's name, so that the host can load it
            var runtimePath = Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "libcoreclr.so");

            if (!NativeLibrary.TryLoad(runtimePath, out var runtime)
                || !NativeLibrary.TryGetExport(runtime, "mono_parse_default_optimizations", out var parseDefaultOptimizations)
                || !NativeLibrary.TryGetExport(runtime, "mono_set_defaults", out var setDefaults))
            {
                return false;
            }

            var optimizationsPtr = Marshal.StringToHGlobalAnsi(optimizations);
            try
            {
                // Default optimizations + the given ones, same as -O=<optimizations>
                var flags = ((delegate* unmanaged<nint, int>)parseDefaultOptimizations)(optimizationsPtr);

                // Verbose level 0 is the default
                ((delegate* unmanaged<int, uint, void>)setDefaults)(0, (uint)flags);
            }
            finally
            {
                Marshal.FreeHGlobal(optimizationsPtr);
            }

            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to apply Mono JIT optimizations ({optimizations}): {ex.Message}");

            return false;
        }
    }
}

#endif
