using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace FamilyQuant.Report;

/// <summary>Exact cell strings on disk, with bounded row reads and 64-bit file offsets.
/// No table-sized string, byte buffer or cell-string collection is retained.</summary>
public sealed class ReportDiskRows : IReadOnlyList<IReadOnlyList<string>>, IDisposable
{
    private FileStream? owner;
    private readonly string path;
    private readonly List<long> offsets = new();
    private readonly object rowLock = new();
    private int cachedIndex = -1;
    private IReadOnlyList<string>? cachedRow;
    private ReportDiskRows(FileStream owner, string path) { this.owner = owner; this.path = path; }
    public int Count => offsets.Count;
    public long DiskBytes => owner?.Length ?? throw new ObjectDisposedException(nameof(ReportDiskRows));
    public static ReportDiskRows Create(IEnumerable<IReadOnlyList<string>> rows)
    {
        string parent = Path.Combine(Path.GetTempPath(), "FamilyQuant.Report.Tables"); Directory.CreateDirectory(parent);
        string path = Path.Combine(parent, Guid.NewGuid().ToString("N") + ".rows");
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete, 65536,
            FileOptions.DeleteOnClose | FileOptions.SequentialScan);
        var result = new ReportDiskRows(file, path);
        try
        {
            using var writer = new BinaryWriter(file, new UTF8Encoding(false), leaveOpen: true);
            foreach (var row in rows)
            {
                result.offsets.Add(file.Position); writer.Write(row.Count);
                foreach (string cell in row) writer.Write(cell);
            }
            writer.Flush(); return result;
        }
        catch { result.Dispose(); throw; }
    }
    private BinaryReader Open()
    {
        if (owner == null) throw new ObjectDisposedException(nameof(ReportDiskRows));
        return new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536,
            FileOptions.SequentialScan), Encoding.UTF8);
    }
    private static string[] Read(BinaryReader reader)
    { int count = reader.ReadInt32(); var cells = new string[count]; for (int i = 0; i < count; i++) cells[i] = reader.ReadString(); return cells; }
    public IReadOnlyList<string> this[int index]
    {
        get
        {
            lock (rowLock)
            {
                if (owner == null) throw new ObjectDisposedException(nameof(ReportDiskRows));
                if (cachedIndex == index) return cachedRow!;
                using var reader = Open(); reader.BaseStream.Position = offsets[index];
                cachedRow = Array.AsReadOnly(Read(reader)); cachedIndex = index; return cachedRow;
            }
        }
    }
    public IEnumerator<IReadOnlyList<string>> GetEnumerator()
    { using var reader = Open(); for (int row = 0; row < Count; row++) yield return Read(reader); }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public void Dispose() { owner?.Dispose(); owner = null; }
}
