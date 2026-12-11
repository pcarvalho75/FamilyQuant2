using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace FamilyQuant.Report;

/// <summary>A complete, repeatable native CSV on disk. Table length is not constrained by
/// one managed string. The owning handle deletes its private spool when disposed/collected.</summary>
public sealed class ReportCsvContent : IDisposable, IEnumerable<char>, IEquatable<ReportCsvContent>
{
    internal const int SmallTextLimit = 64 * 1024 * 1024;
    private FileStream? owner;
    private readonly string path;
    internal ReportCsvContent(FileStream stream, string path) { owner = stream; this.path = path; }
    public long ByteLength => owner?.Length ?? throw new ObjectDisposedException(nameof(ReportCsvContent));
    public Stream OpenRead()
    {
        _ = ByteLength;
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.SequentialScan);
    }
    public TextReader OpenText() => new StreamReader(OpenRead(), Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 64 * 1024);
    public void CopyTo(Stream destination, CancellationToken cancellationToken = default)
    {
        using var input = OpenRead(); byte[] buffer = new byte[64 * 1024]; int count;
        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
        { cancellationToken.ThrowIfCancellationRequested(); destination.Write(buffer, 0, count); }
    }
    public void WriteTo(string destination, CancellationToken cancellationToken = default, bool includeByteOrderMark = false)
    {
        string full = Path.GetFullPath(destination); Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string stage = Path.Combine(Path.GetDirectoryName(full)!, ".fq-csv-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (includeByteOrderMark) output.Write(new byte[] { 0xEF, 0xBB, 0xBF });
                CopyTo(output, cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested(); File.Move(stage, full, overwrite: true);
        }
        finally { if (File.Exists(stage)) File.Delete(stage); }
    }
    public string SmallText()
    {
        if (ByteLength > SmallTextLimit) throw new InvalidOperationException("This CSV is disk-backed; use OpenRead, OpenText or WriteTo instead of a single string.");
        using var reader = OpenText(); return reader.ReadToEnd();
    }
    public override string ToString() => SmallText();
    public void Dispose() { owner?.Dispose(); owner = null; }
    public static ReportCsvContent From(string text)
    { using var writer = new ReportCsvBuilder(); writer.Append(text); return writer.Complete(); }
    public static implicit operator ReportCsvContent(string text) => From(text);
    [return: NotNullIfNotNull(nameof(text))]
    public static implicit operator string?(ReportCsvContent? text) => text?.SmallText();
    public static ReportCsvContent operator +(ReportCsvContent left, string right)
    { using var writer = new ReportCsvBuilder(); writer.Append(left); writer.Append(right); return writer.Complete(); }
    public static ReportCsvContent operator +(string left, ReportCsvContent right)
    { using var writer = new ReportCsvBuilder(); writer.Append(left); writer.Append(right); return writer.Complete(); }
    public static ReportCsvContent operator +(ReportCsvContent left, ReportCsvContent right)
    { using var writer = new ReportCsvBuilder(); writer.Append(left); writer.Append(right); return writer.Complete(); }
    public bool Equals(ReportCsvContent? other)
    {
        if (other == null || ByteLength != other.ByteLength) return false;
        if (ReferenceEquals(this, other)) return true;
        using var left = OpenRead(); using var right = other.OpenRead();
        byte[] a = new byte[65536], b = new byte[65536]; int count;
        while ((count = left.Read(a)) > 0) { right.ReadExactly(b.AsSpan(0, count)); if (!a.AsSpan(0, count).SequenceEqual(b.AsSpan(0, count))) return false; }
        return true;
    }
    public override bool Equals(object? other) => other is ReportCsvContent csv && Equals(csv);
    public override int GetHashCode() => ByteLength.GetHashCode();
    public int Length => SmallText().Length;
    public char this[int index] => SmallText()[index];
    public bool Contains(string value) => SmallText().Contains(value, StringComparison.Ordinal);
    public bool Contains(string value, StringComparison comparison) => SmallText().Contains(value, comparison);
    public bool Contains(char value) => SmallText().Contains(value);
    public bool StartsWith(string value, StringComparison comparison = StringComparison.Ordinal) => SmallText().StartsWith(value, comparison);
    public bool EndsWith(string value, StringComparison comparison = StringComparison.Ordinal) => SmallText().EndsWith(value, comparison);
    public string[] Split(char separator, StringSplitOptions options = StringSplitOptions.None) => SmallText().Split(separator, options);
    public string[] Split(string separator, StringSplitOptions options = StringSplitOptions.None) => SmallText().Split(separator, options);
    public string[] Split(char[] separators, StringSplitOptions options = StringSplitOptions.None) => SmallText().Split(separators, options);
    public string[] Split(string[] separators, StringSplitOptions options = StringSplitOptions.None) => SmallText().Split(separators, options);
    public string Replace(string before, string after) => SmallText().Replace(before, after, StringComparison.Ordinal);
    public string Replace(string before, string after, StringComparison comparison) => SmallText().Replace(before, after, comparison);
    public string Trim() => SmallText().Trim();
    public string TrimEnd(params char[] characters) => SmallText().TrimEnd(characters);
    public string TrimStart(params char[] characters) => SmallText().TrimStart(characters);
    public int IndexOf(string value, StringComparison comparison = StringComparison.Ordinal) => SmallText().IndexOf(value, comparison);
    public string Substring(int start) => SmallText()[start..];
    public string Substring(int start, int length) => SmallText().Substring(start, length);
    public IEnumerator<char> GetEnumerator()
    { using var reader = OpenText(); int value; while ((value = reader.Read()) >= 0) yield return (char)value; }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>StringBuilder's append vocabulary, streamed immediately into an owned CSV spool.
/// Only Complete transfers ownership; an exception disposes the incomplete file.</summary>
public sealed class ReportCsvBuilder : IDisposable
{
    private FileStream? stream;
    private StreamWriter? writer;
    private readonly string path;
    public ReportCsvBuilder(string initial = "")
    {
        string parent = Path.Combine(Path.GetTempPath(), "FamilyQuant.Report.Tables"); Directory.CreateDirectory(parent);
        path = Path.Combine(parent, Guid.NewGuid().ToString("N") + ".csv");
        stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete,
            64 * 1024, FileOptions.DeleteOnClose | FileOptions.SequentialScan);
        writer = new StreamWriter(stream, new UTF8Encoding(false), 64 * 1024, leaveOpen: true);
        Append(initial);
    }
    public ReportCsvBuilder Append(string? value) { (writer ?? throw new ObjectDisposedException(nameof(ReportCsvBuilder))).Write(value); return this; }
    public ReportCsvBuilder Append(char value) { (writer ?? throw new ObjectDisposedException(nameof(ReportCsvBuilder))).Write(value); return this; }
    public ReportCsvBuilder Append(object? value) => Append(Convert.ToString(value, CultureInfo.CurrentCulture));
    public ReportCsvBuilder Append(ReportCsvContent value)
    {
        using var reader = value.OpenText(); char[] buffer = new char[32768]; int count;
        while ((count = reader.Read(buffer, 0, buffer.Length)) > 0) writer!.Write(buffer, 0, count);
        return this;
    }
    public ReportCsvBuilder AppendLine(string? value = null) { Append(value); return Append(Environment.NewLine); }
    public ReportCsvBuilder AppendJoin<T>(char separator, IEnumerable<T> values)
    { bool first = true; foreach (var value in values) { if (!first) Append(separator); Append(value); first = false; } return this; }
    public ReportCsvBuilder AppendJoin<T>(string separator, IEnumerable<T> values)
    { bool first = true; foreach (var value in values) { if (!first) Append(separator); Append(value); first = false; } return this; }
    public ReportCsvContent Complete()
    {
        if (writer == null || stream == null) throw new ObjectDisposedException(nameof(ReportCsvBuilder));
        writer.Dispose(); writer = null; var complete = new ReportCsvContent(stream, path); stream = null; return complete;
    }
    public void Dispose() { writer?.Dispose(); stream?.Dispose(); writer = null; stream = null; }
}
