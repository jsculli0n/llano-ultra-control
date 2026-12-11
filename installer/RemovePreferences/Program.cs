using System;
using System.IO;
using System.Security;
using System.Security.Principal;
using Llano.App;
using Llano.Core;

internal static class Program
{
    private static int Main(string[] args)
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (args.Length == 1 && args[0] == "--remove-startup-tasks")
        {
            if (!identity.IsSystem) return 1;
            string launcher = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Llano Ultra Control", "LlanoUltraControl.exe");
            return ScheduledTaskCleanup.Remove(launcher) ? 0 : 1;
        }
        if (identity.IsSystem || identity.IsAnonymous) return 0;

        try
        {
            AppDataFiles.RemoveSettings(AppDataFiles.DirectoryPath);
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            return 1;
        }
    }
}
