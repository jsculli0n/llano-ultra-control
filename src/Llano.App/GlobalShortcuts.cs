using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using Llano.Core;

namespace Llano.App;

// Windows delivers registered shortcuts as messages, so nothing runs until one is pressed.
internal sealed class GlobalShortcuts(Action<ShortcutAction> pressed) : IDisposable
{
    private const int HotkeyMessage = 0x0312, NoRepeat = 0x4000;
    private HwndSource? window;
    private readonly List<int> registered = [];

    // Returns the shortcuts that another program already uses.
    public Shortcut[] Register(Shortcut[] shortcuts)
    {
        Clear();
        if (shortcuts.Length == 0)
        {
            Dispose();
            return [];
        }
        if (window is null)
        {
            window = new(new HwndSourceParameters("LlanoShortcuts") { ParentWindow = new(-3), Width = 0, Height = 0, WindowStyle = 0 });
            window.AddHook(Receive);
        }
        var refused = new List<Shortcut>();
        foreach (var shortcut in shortcuts)
        {
            int id = (int)shortcut.Action + 1;
            if (RegisterHotKey(window.Handle, id, (uint)(shortcut.Modifiers | NoRepeat), (uint)shortcut.Key)) registered.Add(id);
            else refused.Add(shortcut);
        }
        return [.. refused];
    }

    public static string Describe(Shortcut shortcut)
    {
        string keys = "";
        if ((shortcut.Modifiers & 2) != 0) keys += "Ctrl+";
        if ((shortcut.Modifiers & 1) != 0) keys += "Alt+";
        if ((shortcut.Modifiers & 4) != 0) keys += "Shift+";
        if ((shortcut.Modifiers & 8) != 0) keys += "Win+";
        var key = KeyInterop.KeyFromVirtualKey(shortcut.Key);
        return keys + (key is >= Key.D0 and <= Key.D9 ? ((char)('0' + (key - Key.D0))).ToString() : key.ToString());
    }

    private IntPtr Receive(IntPtr handle, int message, IntPtr id, IntPtr keys, ref bool handled)
    {
        if (message != HotkeyMessage) return IntPtr.Zero;
        handled = true;
        pressed((ShortcutAction)((int)id - 1));
        return IntPtr.Zero;
    }

    public void Clear()
    {
        foreach (int id in registered) UnregisterHotKey(window!.Handle, id);
        registered.Clear();
    }

    public void Dispose()
    {
        Clear();
        window?.Dispose();
        window = null;
    }

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}
