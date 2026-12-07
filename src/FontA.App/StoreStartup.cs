using Windows.ApplicationModel;

namespace FontA.App;

/// <summary>
/// "Start with Windows" for the Microsoft Store version. A packaged app can't use the registry Run key (Windows
/// sandboxes it), so it declares a startup task in its package and asks Windows to switch that on.
/// </summary>
internal static class StoreStartup
{
    private const string TaskId = "FontAStartup";   // matches the package manifest

    /// <summary>Whether Windows will start FontA at sign-in, and why not when the person can't change it from here.</summary>
    public static async Task<(bool Enabled, string? Note)> GetAsync()
    {
        try { return Describe((await StartupTask.GetAsync(TaskId)).State); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return (false, "Windows startup isn't available: " + ex.Message); }
    }

    public static async Task<(bool Enabled, string? Note)> SetAsync(bool on)
    {
        try
        {
            var task = await StartupTask.GetAsync(TaskId);
            if (on) return Describe(await task.RequestEnableAsync());
            task.Disable();
            return Describe(task.State);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return (false, "Couldn't change the Windows startup setting: " + ex.Message); }
    }

    private static (bool, string?) Describe(StartupTaskState state) => state switch
    {
        StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy => (true, null),
        StartupTaskState.DisabledByUser => (false, "Windows has FontA switched off at startup. Turn it on in Task Manager > Startup apps, or Settings > Apps > Startup."),
        StartupTaskState.DisabledByPolicy => (false, "This PC's administrator doesn't allow apps to start with Windows."),
        _ => (false, null)
    };

    /// <summary>True when this run was started by Windows at sign-in.</summary>
    public static bool LaunchedAtSignIn()
    {
        try
        {
            return Microsoft.Windows.AppLifecycle.AppInstance.GetCurrent().GetActivatedEventArgs().Kind
                == Microsoft.Windows.AppLifecycle.ExtendedActivationKind.StartupTask;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }
}
