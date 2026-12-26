#if LYNX_MONO

namespace Lynx;

public static class MonoJitOptions
{
    /// <summary>
    /// Outcome of <see cref="TryApply(string)"/>
    /// </summary>
    public static string Status { get; private set; } = "Not applied";

    /// <summary>
    /// Equivalent to MONO_ENV_OPTIONS=-O=<paramref name="optimizations"/> for the methods JIT-compiled after this call,
    /// so it needs to run before any engine code.
    /// Does nothing if MONO_ENV_OPTIONS is set, so that users can override it.
    /// <paramref name="optimizations"/> needs to be valid: Mono exits the process when parsing an unknown optimization name.
    /// </summary>
    /// <returns>Whether the optimizations were applied</returns>
    public static bool TryApply(string optimizations)
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MONO_ENV_OPTIONS")))
        {
            Status = "Skipped, MONO_ENV_OPTIONS is set";
            return false;
        }

        try
        {
            // Default optimizations + the given ones, same as -O=<optimizations>
            var flags = NativeMethods.MonoParseDefaultOptimizations(optimizations);

            // Verbose level 0 is the default
            NativeMethods.MonoSetDefaults(0, (uint)flags);
        }
        catch (DllNotFoundException e)
        {
            Status = $"Failed, {e.GetType().Name}: {e.Message}";
            return false;
        }
        catch (EntryPointNotFoundException e)
        {
            Status = $"Failed, {e.GetType().Name}: {e.Message}";
            return false;
        }

        Status = $"-O={optimizations}";
        return true;
    }
}

#endif
