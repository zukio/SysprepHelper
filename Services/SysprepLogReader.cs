using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal sealed record SysprepLogBaseline(string? Activity, string? Errors);

internal sealed record SysprepDiagnostics(
    string Activity, string Errors, AppxPackage? Package, string? ErrorCode, bool ReadIncomplete);

internal static partial class SysprepLogReader
{
    public const string ActivityFile = "setupact.log";
    public const string ErrorFile = "setuperr.log";

    public static SysprepLogBaseline Mark(string directory) =>
        new(ReadLog(directory, ActivityFile), ReadLog(directory, ErrorFile));

    public static SysprepDiagnostics Read(string directory, SysprepLogBaseline baseline, DateTime startedAt)
    {
        var current = Mark(directory);
        var activity = Parse(baseline.Activity, current.Activity, startedAt);
        var errors = Parse(baseline.Errors, current.Errors, startedAt);
        var entries = activity.Concat(errors).OrderBy(entry => entry.Timestamp).ToArray();
        var package = entries.LastOrDefault(entry => entry.Package is not null)?.Package;
        var code = entries.LastOrDefault(entry => entry.AppxErrorCode is not null)?.AppxErrorCode
            ?? entries.LastOrDefault(entry => entry.ErrorCode is not null)?.ErrorCode;
        return new(
            string.Join(Environment.NewLine, activity.Select(entry => entry.Text)),
            string.Join(Environment.NewLine, errors.Select(entry => entry.Text)),
            package, code,
            baseline.Activity is null || baseline.Errors is null || current.Activity is null || current.Errors is null);
    }

    private static string? ReadLog(string directory, string fileName)
    {
        try
        {
            using var stream = new FileStream(Path.Combine(directory, fileName), FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (FileNotFoundException)
        {
            return "";
        }
        catch (DirectoryNotFoundException)
        {
            return "";
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static List<LogEntry> Parse(string? before, string? after, DateTime startedAt)
    {
        var entries = new List<LogEntry>();
        if (before is null || after is null)
        {
            return entries;
        }

        var startSecond = startedAt.AddTicks(-(startedAt.Ticks % TimeSpan.TicksPerSecond));
        var appended = after.StartsWith(before, StringComparison.Ordinal);
        var current = appended ? after[before.Length..] : after;
        if (appended && before.Length > 0 && before[^1] is not ('\r' or '\n'))
        {
            var endOfOldLine = current.IndexOf('\n');
            current = endOfOldLine < 0 ? "" : current[(endOfOldLine + 1)..];
        }

        using var reader = new StringReader(current);
        while (reader.ReadLine() is { } line)
        {
            var header = PantherLine().Match(line);
            if (!header.Success || !DateTime.TryParseExact(header.Groups["date"].Value,
                "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var timestamp) ||
                timestamp < startSecond || (!appended && timestamp == startSecond))
            {
                continue;
            }

            var severity = header.Groups["severity"].Value;
            var message = header.Groups["message"].Value;
            var packageMatch = PackageError().Match(message);
            AppxPackage? package = null;
            if (severity == "Error" && packageMatch.Success)
            {
                var fullName = packageMatch.Groups["package"].Value;
                if (PackageIdentity().IsMatch(fullName))
                {
                    package = new(fullName[..fullName.IndexOf('_')], fullName);
                }
            }

            // Persist structured diagnostics only, since free-form Panther lines may contain answer-file data.
            var codeMatch = ErrorCode().Match(message);
            var appxCodeMatch = AppxErrorCode().Match(message);
            var appxCode = appxCodeMatch.Success ? appxCodeMatch.Groups["code"].Value : null;
            var code = appxCode ?? (codeMatch.Success ? codeMatch.Groups["code"].Value : null);
            var operation = OperationName().Match(message).Value;
            var detail = package is not null ? $"Appx プロビジョニング不整合: {package.FullName}" : operation;
            if (severity != "Info" || detail.Length > 0)
            {
                entries.Add(new(timestamp,
                    $"{header.Groups["date"].Value}, {severity} SYSPRP {detail} {code}".TrimEnd(), package, code, appxCode));
            }
        }

        return entries;
    }

    private sealed record LogEntry(DateTime Timestamp, string Text, AppxPackage? Package, string? ErrorCode, string? AppxErrorCode);

    [GeneratedRegex(@"^(?<date>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}),\s*(?<severity>Info|Warning|Error)\s+(?:\[0x[0-9a-fA-F]+\]\s*)?SYSPRP\s+(?<message>.*)$")]
    private static partial Regex PantherLine();

    // The error wording is documented by Microsoft and appears in Guy Leech's reference script.
    [GeneratedRegex(@"^Package (?<package>\S+) was installed for a user, but not provisioned for all users\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PackageError();

    [GeneratedRegex(@"\A[A-Za-z0-9.-]+_[0-9]+(?:\.[0-9]+){3}_[A-Za-z0-9]+_[A-Za-z0-9.~\-]*_[a-zA-Z0-9]{13}\z")]
    private static partial Regex PackageIdentity();

    [GeneratedRegex(@"\b(?:hr|hresult|dwRet|error code)\s*[:=]\s*(?<code>0x[0-9a-f]{4,8})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ErrorCode();

    [GeneratedRegex(@"\AFailed to remove apps for the current user:\s*(?<code>0x[0-9a-f]{4,8})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AppxErrorCode();

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9]*::[A-Za-z][A-Za-z0-9]*(?=:)")]
    private static partial Regex OperationName();
}
