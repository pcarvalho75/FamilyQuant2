using FamilyQuant.Operations;
using FamilyQuant.Report;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FamilyQuant;

/// <summary>An export could not be fully rolled back. Keep its private staging folder for recovery.</summary>
public sealed class ReportPublicationRecoveryException : IOException
{
    public string RecoveryDirectory { get; }
    internal ReportPublicationRecoveryException(string directory, Exception failure)
        : base("Report publication could not be fully restored. Recovery copies remain in " + directory + ".", failure)
        => RecoveryDirectory = directory;
}

/// <summary>Publishes staged Word, workbook and HTML in one operation commit. A failure or cancellation
/// between renames restores previous files and removes new files. A late successful commit wins Cancel.</summary>
public static class ReportArtifactPublication
{
    public static void Publish(string stagedWord, string stagedWorkbook, string wordDestination,
        OperationContext operation, Action<int>? afterPublication = null,
        IReadOnlyList<(string Source, string Destination)>? companionFiles = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        string stageWord = Path.GetFullPath(stagedWord), stageBook = Path.GetFullPath(stagedWorkbook);
        string stageHtml = HtmlReportWriter.PathForReport(stageWord);
        string destinationWord = Path.GetFullPath(wordDestination), destinationBook = ReportSupplementWorkbook.PathForReport(destinationWord);
        string destinationHtml = HtmlReportWriter.PathForReport(destinationWord);
        string directory = Path.GetDirectoryName(stageWord)!;
        if (!File.Exists(stageWord) || !File.Exists(stageBook) || !File.Exists(stageHtml))
            throw new FileNotFoundException("The staged Word report, supplement workbook and HTML report must all be complete before publication.");
        if (!string.Equals(directory, Path.GetDirectoryName(stageBook), StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetPathRoot(directory), Path.GetPathRoot(destinationWord), StringComparison.OrdinalIgnoreCase)
            || string.Equals(stageWord, destinationWord, StringComparison.OrdinalIgnoreCase)
            || string.Equals(stageBook, destinationBook, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Report artifacts must be staged together beside their destination on the same volume.");
        var companions = companionFiles ?? Array.Empty<(string Source, string Destination)>();
        string nativeDirectory = Path.Combine(Path.GetDirectoryName(destinationWord)!, Path.GetFileNameWithoutExtension(destinationWord) + "_data");
        foreach (var companion in companions)
        {
            string from = Path.GetFullPath(companion.Source), to = Path.GetFullPath(companion.Destination);
            if (!from.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Path.GetDirectoryName(to), nativeDirectory, StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(from) != Path.GetFileName(to) || !File.Exists(from))
                throw new ArgumentException("Native report files must be complete in the report's private stage and target its companion data folder.");
        }
        if (companions.Count > 0) Directory.CreateDirectory(nativeDirectory);
        var source = new[] { stageWord, stageBook, stageHtml }.Concat(companions.Select(c => Path.GetFullPath(c.Source))).ToArray();
        var destination = new[] { destinationWord, destinationBook, destinationHtml }.Concat(companions.Select(c => Path.GetFullPath(c.Destination))).ToArray();
        if (destination.Distinct(StringComparer.OrdinalIgnoreCase).Count() != destination.Length)
            throw new ArgumentException("Report destinations must be unique.");
        var backup = source.Select(_ => Path.Combine(directory, ".previous-artifact-" + Guid.NewGuid().ToString("N"))).ToArray();
        var published = new bool[source.Length];
        var existed = new bool[source.Length];
        bool recovery = false;
        try
        {
            operation.Commit(() =>
            {
                try
                {
                    for (int i = 0; i < source.Length; i++)
                    {
                        operation.ThrowIfCancellationRequested();
                        existed[i] = File.Exists(destination[i]);
                        if (existed[i]) File.Copy(destination[i], backup[i]);
                    }
                    for (int i = 0; i < source.Length; i++)
                    {
                        operation.ThrowIfCancellationRequested();
                        File.Move(source[i], destination[i], true);
                        published[i] = true;
                        if (i < 3) afterPublication?.Invoke(i + 1);
                        operation.ThrowIfCancellationRequested();
                    }
                }
                catch (Exception failure)
                {
                    var failures = new List<Exception> { failure };
                    for (int i = source.Length - 1; i >= 0; i--)
                    {
                        if (!published[i]) continue;
                        try
                        {
                            if (existed[i]) File.Move(backup[i], destination[i], true);
                            else File.Delete(destination[i]);
                        }
                        catch (Exception rollback) when (rollback is IOException or UnauthorizedAccessException) { failures.Add(rollback); }
                    }
                    if (failures.Count > 1)
                    {
                        recovery = true;
                        throw new ReportPublicationRecoveryException(directory, new AggregateException(failures));
                    }
                    throw;
                }
            });
        }
        finally
        {
            if (!recovery)
                foreach (string path in backup)
                    try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
