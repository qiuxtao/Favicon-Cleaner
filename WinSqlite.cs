using System;
using System.Runtime.InteropServices;

namespace FaviconCleaner;

internal sealed class WinSqlite : IDisposable
{
    private const int Ok = 0;
    private const int Busy = 5;
    private const int Locked = 6;
    private const int Row = 100;
    private const int Done = 101;
    private const int ReadOnly = 0x01;
    private const int ReadWrite = 0x02;
    private const string SqliteLibrary = "winsqlite3.dll";

    private nint handle;

    internal WinSqlite(string path, bool readOnly)
    {
        int result = sqlite3_open_v2(path, out handle, readOnly ? ReadOnly : ReadWrite, 0);
        try
        {
            Check(result);
            Check(sqlite3_busy_timeout(handle, 1500));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal Statement Prepare(string sql)
    {
        Check(sqlite3_prepare_v2(handle, sql, -1, out nint statement, 0));
        return new Statement(this, statement);
    }

    internal void Execute(string sql)
    {
        using Statement statement = Prepare(sql);
        statement.Step();
    }

    public void Dispose()
    {
        if (handle == 0)
            return;

        // SQLite rolls back any uncommitted transaction when the connection closes.
        sqlite3_close_v2(handle);
        handle = 0;
    }

    private void Check(int result)
    {
        if (result == Ok)
            return;

        if ((result & 0xff) is Busy or Locked)
            throw new InvalidOperationException("Favicon 数据库正被占用，请彻底关闭浏览器后重试。");

        string? detail = handle == 0 ? null : Marshal.PtrToStringUTF8(sqlite3_errmsg(handle));
        throw new InvalidOperationException($"无法操作 Favicon 数据库（SQLite {result}）。{detail}");
    }

    internal sealed class Statement : IDisposable
    {
        private readonly WinSqlite connection;
        private nint handle;

        internal Statement(WinSqlite connection, nint handle)
        {
            this.connection = connection;
            this.handle = handle;
        }

        internal bool Step()
        {
            int result = sqlite3_step(handle);
            if (result == Row)
                return true;
            if (result != Done)
                connection.Check(result);
            return false;
        }

        internal long GetInt64(int column) => sqlite3_column_int64(handle, column);

        internal string GetText(int column)
        {
            nint value = sqlite3_column_text(handle, column);
            return Marshal.PtrToStringUTF8(value) ?? string.Empty;
        }

        internal void Execute(long value)
        {
            connection.Check(sqlite3_bind_int64(handle, 1, value));
            Step();
            connection.Check(sqlite3_reset(handle));
        }

        public void Dispose()
        {
            if (handle == 0)
                return;

            sqlite3_finalize(handle);
            handle = 0;
        }
    }

    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int sqlite3_open_v2(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string filename, out nint db, int flags, nint vfs);

    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int sqlite3_close_v2(nint db);

    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint sqlite3_errmsg(nint db);

    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int sqlite3_busy_timeout(nint db, int milliseconds);

    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int sqlite3_prepare_v2(
        nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int bytes, out nint statement, nint tail);

    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int sqlite3_finalize(nint statement);

    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int sqlite3_step(nint statement);

    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int sqlite3_reset(nint statement);

    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int sqlite3_bind_int64(nint statement, int index, long value);

    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern long sqlite3_column_int64(nint statement, int column);

    [DllImport(SqliteLibrary, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint sqlite3_column_text(nint statement, int column);
}
