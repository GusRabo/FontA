using System.Runtime.InteropServices;
using System.Text;

namespace FontA.Core.Activation;

/// <summary>
/// Tells whether FontA is running as an installed Windows app package (the Microsoft Store version) rather than from
/// the normal installer. A package runs with a few differences that FontA adapts to: Windows sandboxes its registry
/// and AppData writes (so it can't install fonts or add itself to Run), and the Store, not FontA, delivers updates.
/// </summary>
public static class PackageIdentity
{
    private const int ErrorInsufficientBuffer = 122;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref uint length, StringBuilder? name);

    /// <summary>True only for the packaged (Store) build. Always false for the installer and portable builds.</summary>
    public static bool IsPackaged { get; } = Detect();

    private static bool Detect()
    {
#if DEBUG
        // Test hook: pretend to be the Store version (without installing a package) to exercise that behaviour. Debug builds only.
        if (Environment.GetEnvironmentVariable("FONTA_DEBUG_PACKAGED") == "1") return true;
#endif
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            uint length = 0;
            // With no buffer, a packaged process answers "buffer too small"; an unpackaged one answers "no package".
            return GetCurrentPackageFullName(ref length, null) == ErrorInsufficientBuffer;
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            return false;   // very old Windows without package support
        }
    }
}
