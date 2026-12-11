using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Llano.App;

internal static class ScheduledTaskCleanup
{
    private const int TaskNotFound = unchecked((int)0x80070002);

    public static bool Remove(string launcherPath)
    {
        try
        {
            var type = Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!;
            dynamic service = Activator.CreateInstance(type)!;
            service.Connect();
            dynamic root = service.GetFolder("\\");
            var names = new List<string>();
            bool complete = true;
            foreach (dynamic task in root.GetTasks(1))
            {
                string name = task.Name;
                bool telemetry = name.StartsWith("LlanoUltraControl-Telemetry-S-1-", StringComparison.OrdinalIgnoreCase);
                if (!telemetry && !name.StartsWith("LlanoUltraControl-S-1-", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    dynamic actions = task.Definition.Actions;
                    if (actions.Count == 1 && actions[1].Type == 0 &&
                        string.Equals((string)actions[1].Path, launcherPath, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals((string)actions[1].Arguments, telemetry ? "--telemetry-helper" : "--tray", StringComparison.Ordinal))
                        names.Add(name);
                }
                catch (Exception error) when (error.HResult == TaskNotFound) { }
                catch (Exception error) { Debug.WriteLine(error); complete = false; }
            }
            foreach (string name in names)
            {
                try { root.DeleteTask(name, 0); }
                catch (Exception error) when (error.HResult == TaskNotFound) { }
                catch (Exception error) { Debug.WriteLine(error); complete = false; }
            }
            return complete;
        }
        catch (Exception error) { Debug.WriteLine(error); return false; }
    }
}
