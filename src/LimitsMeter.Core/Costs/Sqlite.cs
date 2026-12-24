using System.Runtime.InteropServices;

namespace LimitsMeter.Core.Costs;

/// <summary>Reads a database with the library that is a part of Windows 10 and 11.</summary>
internal sealed class Sqlite : IDisposable
{
    private const string Library = "winsqlite3.dll";
    private const int Row = 100, Done = 101, ReadOnly = 1;
    private readonly IntPtr database;

    private Sqlite(IntPtr database) => this.database = database;

    public static Sqlite? Open(string path)
    {
        try
        {
            var answer = sqlite3_open_v2(path, out var database, ReadOnly, IntPtr.Zero);
            var result = new Sqlite(database);
            if (answer == 0)
            {
                _ = sqlite3_busy_timeout(database, 500); // Its program may be writing.
                return result;
            }
            result.Dispose();
            return null;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    /// <summary>False when the database has no such table or is busy.</summary>
    public bool Each(string question, int columns, Action<Cells> take)
    {
        if (sqlite3_prepare_v2(database, question, -1, out var statement, IntPtr.Zero) != 0) return false;
        try
        {
            if (sqlite3_column_count(statement) != columns) return false;
            int answer;
            while ((answer = sqlite3_step(statement)) == Row) take(new(statement));
            return answer == Done;
        }
        finally { _ = sqlite3_finalize(statement); }
    }

    public void Dispose() => _ = sqlite3_close_v2(database);

    /// <summary>One row, only until the next one.</summary>
    internal readonly struct Cells(IntPtr statement)
    {
        public long Number(int column) => sqlite3_column_int64(statement, column);

        public byte[] Blob(int column)
        {
            var place = sqlite3_column_blob(statement, column);
            var result = new byte[place == IntPtr.Zero ? 0 : sqlite3_column_bytes(statement, column)];
            if (result.Length > 0) Marshal.Copy(place, result, 0, result.Length);
            return result;
        }
    }

    [DllImport(Library)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr database, int flags, IntPtr system);
    [DllImport(Library)] private static extern int sqlite3_close_v2(IntPtr database);
    [DllImport(Library)] private static extern int sqlite3_busy_timeout(IntPtr database, int milliseconds);
    [DllImport(Library)] private static extern int sqlite3_prepare_v2(IntPtr database, [MarshalAs(UnmanagedType.LPUTF8Str)] string question, int length, out IntPtr statement, IntPtr rest);
    [DllImport(Library)] private static extern int sqlite3_step(IntPtr statement);
    [DllImport(Library)] private static extern int sqlite3_finalize(IntPtr statement);
    [DllImport(Library)] private static extern int sqlite3_column_count(IntPtr statement);
    [DllImport(Library)] private static extern long sqlite3_column_int64(IntPtr statement, int column);
    [DllImport(Library)] private static extern IntPtr sqlite3_column_blob(IntPtr statement, int column);
    [DllImport(Library)] private static extern int sqlite3_column_bytes(IntPtr statement, int column);
}

/// <summary>Single fields of a protobuf message without its description.</summary>
internal static class Proto
{
    /// <summary>0 when there is none.</summary>
    public static long Number(ReadOnlySpan<byte> message, int field) { Find(message, field, out var number, out _); return number; }

    /// <summary>Empty when there is none.</summary>
    public static ReadOnlySpan<byte> Bytes(ReadOnlySpan<byte> message, int field) { Find(message, field, out _, out var bytes); return bytes; }

    private static void Find(ReadOnlySpan<byte> message, int field, out long number, out ReadOnlySpan<byte> bytes)
    {
        number = 0;
        bytes = default;
        while (Varint(ref message, out var tag))
        {
            var (name, value, skip, inside) = ((int)(tag >> 3), 0UL, 0UL, false);
            switch (tag & 7)
            {
                case 0: if (!Varint(ref message, out value)) return; break;
                case 1: skip = 8; break;
                case 5: skip = 4; break;
                case 2: if (!Varint(ref message, out skip)) return; inside = true; break;
                default: return;
            }
            if (skip > (ulong)message.Length) return;
            if (name == field)
            {
                if (inside) bytes = message[..(int)skip];
                else number = value <= long.MaxValue ? (long)value : 0;
                return;
            }
            message = message[(int)skip..];
        }
    }

    private static bool Varint(ref ReadOnlySpan<byte> message, out ulong value)
    {
        value = 0;
        for (var i = 0; i < message.Length && i < 10; i++)
        {
            value |= (ulong)(message[i] & 127) << (7 * i);
            if (message[i] >= 128) continue;
            message = message[(i + 1)..];
            return true;
        }
        return false;
    }
}
