using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SysprepHelper.Models;
using SysprepHelper.Resources;

namespace SysprepHelper.Services;

internal sealed record SysprepDiagnostics(
    string Activity, string Errors, AppxPackage? Package, string? ErrorCode, bool ReadIncomplete, bool HasFailure);

internal sealed partial class SysprepLogReader(string directory)
{
    public const string ActivityFile = "setupact.log";
    public const string ErrorFile = "setuperr.log";

    private readonly string? _activityBaseline = ReadLog(directory, ActivityFile, missingAsEmpty: true);
    private readonly string? _errorsBaseline = ReadLog(directory, ErrorFile, missingAsEmpty: true);
    private List<LogEntry> _activity = [];
    private List<LogEntry> _errors = [];

    public SysprepDiagnostics Read(DateTime startedAt)
    {
        var activityRead = Refresh(ActivityFile, _activityBaseline, startedAt, ref _activity);
        var errorsRead = Refresh(ErrorFile, _errorsBaseline, startedAt, ref _errors);
        var entries = _activity.Concat(_errors).OrderBy(entry => entry.Timestamp).ToArray();
        var package = entries.LastOrDefault(entry => entry.Package is not null)?.Package;
        var code = entries.LastOrDefault(entry => entry.AppxErrorCode is not null)?.AppxErrorCode
            ?? entries.LastOrDefault(entry => entry.IsFailure && entry.ErrorCode is not null)?.ErrorCode
            ?? entries.LastOrDefault(entry => entry.ErrorCode is not null)?.ErrorCode;
        return new(
            string.Join(Environment.NewLine, _activity.Select(entry => entry.Text)),
            string.Join(Environment.NewLine, _errors.Select(entry => entry.Text)),
            package, code, !activityRead || !errorsRead, entries.Any(entry => entry.IsFailure));
    }

    private bool Refresh(string fileName, string? baseline, DateTime startedAt, ref List<LogEntry> lastRead)
    {
        var current = ReadLog(directory, fileName, missingAsEmpty: lastRead.Count == 0);
        if (baseline is null || current is null)
        {
            return false;
        }

        lastRead = Parse(baseline, current, startedAt);
        return true;
    }

    private static string? ReadLog(string directory, string fileName, bool missingAsEmpty)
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
            return missingAsEmpty ? "" : null;
        }
        catch (DirectoryNotFoundException)
        {
            return missingAsEmpty ? "" : null;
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

    private static List<LogEntry> Parse(string before, string after, DateTime startedAt)
    {
        var entries = new List<LogEntry>();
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
            var appxCode = severity == "Error" && appxCodeMatch.Success ? appxCodeMatch.Groups["code"].Value : null;
            var failedHResultMatch = FailedHResult().Match(message);
            var failedHResult = severity == "Error" && failedHResultMatch.Success
                ? failedHResultMatch.Groups["code"].Value : null;
            var code = appxCode ?? failedHResult ?? (codeMatch.Success ? codeMatch.Groups["code"].Value : null);
            var isFailure = severity == "Error" && (packageMatch.Success || appxCode is not null
                || failedHResult is not null || ExecutionFailure().IsMatch(message));
            var operation = OperationName().Match(message).Value;
            var detail = package is not null ? Strings.Format(Strings.AppxLogDetail, package.FullName) : operation;
            if (severity != "Info" || detail.Length > 0)
            {
                entries.Add(new(timestamp,
                    $"{header.Groups["date"].Value}, {severity} SYSPRP {detail} {code}".TrimEnd(),
                    package, severity == "Error" ? code : null, appxCode, isFailure));
            }
        }

        return entries;
    }

    private sealed record LogEntry(DateTime Timestamp, string Text, AppxPackage? Package, string? ErrorCode,
        string? AppxErrorCode, bool IsFailure);

    [GeneratedRegex(@"^(?<date>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}),\s*(?<severity>Info|Warning|Error)\s+(?:\[0x[0-9a-fA-F]+\]\s*)?SYSPRP\s+(?<message>.*)$")]
    private static partial Regex PantherLine();

    // The error wording is documented by Microsoft and appears in Guy Leech's reference script.
    [GeneratedRegex(@"^Package (?<package>\S+) was installed for a user, but not provisioned for all users\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PackageError();

    [GeneratedRegex(@"\A[A-Za-z0-9.-]+_[0-9]+(?:\.[0-9]+){3}_[A-Za-z0-9]+_[A-Za-z0-9.~\-]*_[a-zA-Z0-9]{13}\z")]
    private static partial Regex PackageIdentity();

    [GeneratedRegex(@"\b(?:hr|hresult|dwRet|error code)\s*[:=]\s*(?<code>0x[0-9a-f]{4,8})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ErrorCode();

    // HRESULT failures have their high (severity) bit set. A nonzero success code is still a success.
    [GeneratedRegex(@"\b(?:hr|hresult)\s*[:=]\s*(?<code>0x[89a-f][0-9a-f]{7})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FailedHResult();

    [GeneratedRegex(@"\AFailed to remove apps for the current user:\s*(?<code>0x[0-9a-f]{4,8})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AppxErrorCode();

    // Panther also records errors in ancillary operations; identify explicit execution/validation failures.
    [GeneratedRegex(@"\A(?:WinMain:\s*(?:Hit failure|Hit error|Failed to|An error occurred)"
        + @"|RunDlls:.*halting sysprep execution|RunPlatformActions:\s*Failed"
        + @"|SysprepSession::(?:Validate|Execute):\s*Error|ActionPlatform::LaunchModule:\s*Failure occurred)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExecutionFailure();

    [GeneratedRegex(@"\A(?:[A-Za-z][A-Za-z0-9]*::[A-Za-z][A-Za-z0-9]*|WinMain|RunDlls|RunPlatformActions)(?=:)")]
    private static partial Regex OperationName();
}
