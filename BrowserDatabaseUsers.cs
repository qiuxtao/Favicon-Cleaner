using System.Runtime.InteropServices;
using System.Text;

namespace FaviconCleaner;

internal static class BrowserDatabaseUsers
{
    private const string RestartManagerLibrary = "rstrtmgr.dll";
    private const int Success = 0;
    private const int MoreData = 234;

    internal static (int ProcessId, long CreationTime)[] Find(IEnumerable<string> databasePaths)
    {
        string[] paths = databasePaths.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (paths.Length == 0 || RmStartSession(out uint session, 0, new StringBuilder(33)) != Success)
        {
            return [];
        }

        try
        {
            if (RmRegisterResources(session, (uint)paths.Length, paths, 0, 0, 0, 0) != Success)
            {
                return [];
            }

            uint capacity = 0;
            ProcessInfo[]? processes = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                int result = RmGetList(session, out uint needed, ref capacity, processes, out _);
                if (result == Success)
                {
                    return processes is null ? [] : processes.Take((int)capacity)
                        .Select(process => (process.Identity.ProcessId, process.Identity.CreationTime))
                        .ToArray();
                }

                if (result != MoreData || needed == 0)
                {
                    break;
                }

                capacity = needed;
                processes = new ProcessInfo[capacity];
            }

            return [];
        }
        finally
        {
            RmEndSession(session);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UniqueProcess
    {
        internal int ProcessId;
        private uint _creationTimeLow;
        private uint _creationTimeHigh;

        internal readonly long CreationTime => ((long)_creationTimeHigh << 32) | _creationTimeLow;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessInfo
    {
        internal UniqueProcess Identity;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        private string _applicationName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        private string _serviceName;
        private int _applicationType;
        private uint _applicationStatus;
        private uint _sessionId;
        [MarshalAs(UnmanagedType.Bool)]
        private bool _restartable;
    }

    [DllImport(RestartManagerLibrary, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int RmStartSession(out uint session, uint flags, [Out] StringBuilder key);

    [DllImport(RestartManagerLibrary, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int RmRegisterResources(uint session, uint fileCount,
        [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)] string[] files,
        uint applicationCount, nint applications, uint serviceCount, nint services);

    [DllImport(RestartManagerLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int RmGetList(uint session, out uint needed, ref uint capacity,
        [Out] ProcessInfo[]? processes, out uint rebootReasons);

    [DllImport(RestartManagerLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int RmEndSession(uint session);
}
