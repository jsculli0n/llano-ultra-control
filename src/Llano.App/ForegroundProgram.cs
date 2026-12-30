using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Llano.App;

internal static class ForegroundProgram
{
    public static uint ProcessId()
    {
        _ = GetWindowThreadProcessId(GetForegroundWindow(), out uint process);
        return process;
    }

    // Limited query access works for elevated programs too, and doesn't touch their memory.
    public static string? NameOf(uint process)
    {
        using var handle = OpenProcess(0x1000, false, process);
        if (handle.IsInvalid) return null;
        // A finished process keeps its id while another program still holds a handle to it.
        if (!GetExitCodeProcess(handle, out uint code) || code != 259) return null;
        var path = new char[1024];
        int length = path.Length;
        return QueryFullProcessImageName(handle, 0, path, ref length) ? Path.GetFileName(path.AsSpan(0, length)).ToString() : null;
    }

    public static string[] RunningPrograms()
    {
        var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id != Environment.ProcessId && process.MainWindowHandle != IntPtr.Zero &&
                        NameOf((uint)process.Id) is { } name) names.Add(name);
                }
                catch (InvalidOperationException) { }
            }
        }
        names.ExceptWith(["explorer.exe", "ApplicationFrameHost.exe", "TextInputHost.exe"]);
        return [.. names];
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("kernel32.dll")] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint process);
    [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint code);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, [Out] char[] name, ref int size);
}
