using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AgentTerminalNotifier;

internal static class Native
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, Pid;
        public IntPtr Heap;
        public uint Module, Threads, ParentPid;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo { public uint Size; public IntPtr Hwnd; public uint Flags, Count, Timeout; }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] private static extern int GetWindowTextLengthW(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr hwnd, int index);
    private delegate bool EnumWindowsCallback(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool FlashWindowEx(ref FlashInfo info);

    internal static List<int> Ancestors(int pid)
    {
        var parents = new Dictionary<int, int>();
        IntPtr snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == new IntPtr(-1)) throw new InvalidOperationException("Process snapshot failed");
        try
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>(), Exe = "" };
            if (Process32FirstW(snapshot, ref entry))
                do { parents[(int)entry.Pid] = (int)entry.ParentPid; } while (Process32NextW(snapshot, ref entry));
        }
        finally { CloseHandle(snapshot); }
        var result = new List<int>();
        while (pid > 0 && !result.Contains(pid) && result.Count < 64)
        {
            result.Add(pid);
            if (!parents.TryGetValue(pid, out pid)) break;
        }
        return result;
    }

    internal static uint WindowPid(IntPtr hwnd) { GetWindowThreadProcessId(hwnd, out uint pid); return pid; }
    internal static bool ValidWindow(IntPtr hwnd, uint pid)
    {
        if (hwnd == IntPtr.Zero || pid == 0 || !IsWindow(hwnd) || WindowPid(hwnd) != pid) return false;
        try { using var process = Process.GetProcessById((int)pid); return process.ProcessName is "Code" or "Code - Insiders"; }
        catch (ArgumentException) { return false; }
    }
    internal static bool IsApp(string source, string process) => source switch
    {
        "claude" => process.Equals("claude", StringComparison.OrdinalIgnoreCase),
        "codex" => process.Equals("ChatGPT", StringComparison.OrdinalIgnoreCase) || process.Equals("Codex", StringComparison.OrdinalIgnoreCase),
        "hook" => IsApp("claude", process) || IsApp("codex", process),
        _ => false
    };
    private static string ProcessName(int pid)
    {
        try { using var process = Process.GetProcessById(pid); return process.ProcessName; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return ""; }
    }
    private static IntPtr MainWindow(int pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            // Skip hidden, owned, untitled and tool windows such as tray hosts and overlays.
            if (WindowPid(hwnd) != pid || !IsWindowVisible(hwnd) || GetWindow(hwnd, 4) != IntPtr.Zero || GetWindowTextLengthW(hwnd) == 0 || (GetWindowLongW(hwnd, -20) & 0x80) != 0) return true;
            found = hwnd;
            return false;
        }, IntPtr.Zero);
        return found;
    }
    internal static uint FindApp(string source, List<int> ancestors) => FindApp(source, ancestors, pid => MainWindow(pid), ProcessName);
    internal static uint FindApp(string source, List<int> ancestors, Func<int, IntPtr> window, Func<int, string> name)
    {
        foreach (int pid in ancestors)
            if (window(pid) != IntPtr.Zero) return IsApp(source, name(pid)) ? (uint)pid : 0;
        return 0;
    }
    internal static IntPtr AppWindow(uint pid) => pid <= int.MaxValue && IsApp("hook", ProcessName((int)pid)) ? MainWindow((int)pid) : IntPtr.Zero;
    internal static void FlashApp(uint pid)
    {
        IntPtr hwnd = pid == 0 ? IntPtr.Zero : AppWindow(pid);
        if (hwnd != IntPtr.Zero && hwnd != GetForegroundWindow()) Flash(hwnd);
    }
    internal static IntPtr CaptureWindow(int extensionPid)
    {
        IntPtr hwnd = GetForegroundWindow();
        uint pid = WindowPid(hwnd);
        return ValidWindow(hwnd, pid) && Ancestors(extensionPid).Contains((int)pid) ? hwnd : IntPtr.Zero;
    }
    internal static void Restore(IntPtr hwnd)
    {
        if (IsIconic(hwnd)) ShowWindow(hwnd, 9); // SW_RESTORE would also shrink a maximized window.
        if (!SetForegroundWindow(hwnd)) throw new InvalidOperationException("Windows denied foreground activation");
    }
    internal static void Flash(IntPtr hwnd)
    {
        var info = new FlashInfo { Size = (uint)Marshal.SizeOf<FlashInfo>(), Hwnd = hwnd, Flags = 2, Count = 5, Timeout = 0 };
        FlashWindowEx(ref info);
    }
}
