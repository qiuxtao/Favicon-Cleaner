using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace FaviconCleaner;

internal enum BrowserKind { Chrome, Edge, Brave, Vivaldi, Chromium }

internal sealed record BrowserProcessMatch(
    string Browser, string ProcessName, int ProcessId, string ExecutablePath, long StartedAt, BrowserKind Kind, bool UsesDatabase);

internal sealed record BrowserProcessStopResult(string[] Failures);

internal static class BrowserProcesses
{
    private const uint ProcessTerminate = 0x0001;
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint Synchronize = 0x00100000;
    private const uint TokenQuery = 0x0008;
    private const int TokenSessionId = 12;
    private const int ErrorInvalidParameter = 87;
    private const uint WaitObject0 = 0;
    private const uint WaitTimeout = 258;
    private const int ExitTimeoutMilliseconds = 3500;

    private sealed record BrowserExecutable(BrowserKind Kind, string Browser, string ProcessName, string ExecutableSuffix, string ProductName);

    private static readonly BrowserExecutable[] Executables =
    [
        new(BrowserKind.Chrome, "Google Chrome", "chrome", @"\Google\Chrome\Application\chrome.exe", "Google Chrome"),
        new(BrowserKind.Edge, "Microsoft Edge", "msedge", @"\Microsoft\Edge\Application\msedge.exe", "Microsoft Edge"),
        new(BrowserKind.Brave, "Brave", "brave", @"\BraveSoftware\Brave-Browser\Application\brave.exe", "Brave Browser"),
        new(BrowserKind.Vivaldi, "Vivaldi", "vivaldi", @"\Vivaldi\Application\vivaldi.exe", "Vivaldi"),
        new(BrowserKind.Chromium, "Chromium", "chrome", @"\Chromium\Application\chrome.exe", "Chromium"),
        new(BrowserKind.Chromium, "Chromium", "chromium", @"\Chromium\Application\chromium.exe", "Chromium")
    ];

    internal static BrowserProcessMatch[] Find(IReadOnlyCollection<BrowserProfile> profiles)
    {
        using var currentProcess = Process.GetCurrentProcess();
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.User is not { } user)
        {
            return [];
        }

        int sessionId = currentProcess.SessionId;
        var browsers = profiles.Select(profile => profile.Kind).OfType<BrowserKind>().ToHashSet();
        var browserPids = new HashSet<int>();
        foreach (string name in Executables.Where(exe => browsers.Contains(exe.Kind)).Select(exe => exe.ProcessName).Distinct())
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    browserPids.Add(process.Id);
                }
            }
        }

        var databaseUsers = BrowserDatabaseUsers.Find(profiles.Where(profile => profile.Kind is null).Select(profile => profile.DatabasePath))
            .ToHashSet();
        var matches = new List<BrowserProcessMatch>();
        foreach (int pid in browserPids.Union(databaseUsers.Select(process => process.ProcessId)))
        {
            using var handle = OpenProcess(ProcessQueryLimitedInformation | Synchronize, false, pid);
            if (handle.IsInvalid || WaitForSingleObject(handle, 0) != WaitTimeout ||
                !TryReadIdentity(handle, out string path, out long startedAt))
            {
                continue;
            }

            bool usesDatabase = databaseUsers.Contains((pid, startedAt));
            var executable = GetExecutable(path, allowPortable: usesDatabase);
            if (executable is null || (!usesDatabase && !browsers.Contains(executable.Kind)) ||
                !IsSameUserSession(handle, user, sessionId))
            {
                continue;
            }

            matches.Add(new BrowserProcessMatch(executable.Browser, executable.ProcessName, pid, path, startedAt,
                executable.Kind, usesDatabase));
        }

        return matches.ToArray();
    }

    internal static BrowserProcessStopResult Stop(IReadOnlyCollection<BrowserProcessMatch> matches)
    {
        using var currentProcess = Process.GetCurrentProcess();
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.User is not { } user)
        {
            return new BrowserProcessStopResult(["无法确认当前 Windows 用户。"]);
        }

        int sessionId = currentProcess.SessionId;
        var failures = new List<string>();
        var stopping = new List<(SafeProcessHandle Handle, string Label)>();
        try
        {
            foreach (var match in matches.DistinctBy(match => match.ProcessId).OrderBy(match => match.StartedAt))
            {
                string label = $"{match.Browser}（PID {match.ProcessId}）";
                var handle = OpenProcess(ProcessTerminate | ProcessQueryLimitedInformation | Synchronize, false, match.ProcessId);
                bool keepHandle = false;
                try
                {
                    if (handle.IsInvalid)
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error != ErrorInvalidParameter)
                        {
                            failures.Add($"无法结束 {label}。{new Win32Exception(error).Message}");
                        }
                        continue;
                    }

                    if (WaitForSingleObject(handle, 0) == WaitObject0)
                    {
                        continue;
                    }

                    // The same handle identifies the process throughout validation and termination.
                    if (!TryReadIdentity(handle, out string path, out long startedAt))
                    {
                        if (WaitForSingleObject(handle, 0) != WaitObject0)
                        {
                            failures.Add($"无法核对 {label} 的进程身份。");
                        }
                        continue;
                    }

                    if (startedAt != match.StartedAt || !path.Equals(match.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (GetExecutable(path, allowPortable: match.UsesDatabase)?.Kind != match.Kind ||
                        !IsSameUserSession(handle, user, sessionId))
                    {
                        if (WaitForSingleObject(handle, 0) != WaitObject0)
                        {
                            failures.Add($"无法核对 {label} 的浏览器或 Windows 用户。");
                        }
                        continue;
                    }

                    if (!TerminateProcess(handle, 1))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (WaitForSingleObject(handle, 0) != WaitObject0)
                        {
                            failures.Add($"无法结束 {label}。{new Win32Exception(error).Message}");
                        }
                        continue;
                    }

                    stopping.Add((handle, label));
                    keepHandle = true;
                }
                finally
                {
                    if (!keepHandle)
                    {
                        handle.Dispose();
                    }
                }
            }

            var timer = Stopwatch.StartNew();
            foreach (var (handle, label) in stopping)
            {
                uint remaining = (uint)Math.Max(0, ExitTimeoutMilliseconds - timer.ElapsedMilliseconds);
                if (WaitForSingleObject(handle, remaining) != WaitObject0)
                {
                    failures.Add($"{label} 尚未退出。");
                }
            }

            return new BrowserProcessStopResult(failures.ToArray());
        }
        finally
        {
            foreach (var (handle, _) in stopping)
            {
                handle.Dispose();
            }
        }
    }

    private static BrowserExecutable? GetExecutable(string path, bool allowPortable)
    {
        var executable = Executables.FirstOrDefault(exe => path.EndsWith(exe.ExecutableSuffix, StringComparison.OrdinalIgnoreCase));
        if (executable is not null || !allowPortable)
        {
            return executable;
        }

        string fileName = Path.GetFileName(path);
        var candidates = Executables.Where(exe => (exe.ProcessName + ".exe").Equals(fileName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (candidates.Length == 0)
        {
            return null;
        }

        try
        {
            string? product = FileVersionInfo.GetVersionInfo(path).ProductName;
            return candidates.FirstOrDefault(exe => exe.ProductName.Equals(product, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            return null;
        }
    }

    private static bool TryReadIdentity(SafeProcessHandle handle, out string path, out long startedAt)
    {
        path = string.Empty;
        if (!GetProcessTimes(handle, out startedAt, out _, out _, out _))
        {
            return false;
        }

        var fileName = new StringBuilder(32768);
        uint length = (uint)fileName.Capacity;
        if (!QueryFullProcessImageName(handle, 0, fileName, ref length))
        {
            return false;
        }

        path = fileName.ToString();
        return true;
    }

    private static bool IsSameUserSession(SafeProcessHandle process, SecurityIdentifier user, int sessionId)
    {
        if (!OpenProcessToken(process, TokenQuery, out var token))
        {
            token.Dispose();
            return false;
        }

        using (token)
        {
            if (!GetTokenInformation(token, TokenSessionId, out int processSession, sizeof(int), out _) ||
                processSession != sessionId)
            {
                return false;
            }

            try
            {
                using var identity = new WindowsIdentity(token.DangerousGetHandle());
                return identity.User is { } processUser && user.Equals(processUser);
            }
            catch (System.Security.SecurityException)
            {
                return false;
            }
        }
    }

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern SafeProcessHandle OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long creation, out long exit, out long kernel, out long user);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref uint size);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(SafeProcessHandle process, uint exitCode);

    [DllImport("advapi32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(SafeProcessHandle process, uint desiredAccess, out SafeAccessTokenHandle token);

    [DllImport("advapi32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass, out int information,
        uint informationLength, out uint returnLength);
}
