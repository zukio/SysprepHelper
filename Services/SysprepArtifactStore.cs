using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SysprepHelper.Services;

internal sealed record SysprepHistoryEntry(
    string RunId, DateTimeOffset Timestamp, string WindowsBuild, string Operation, string Result,
    string Message, string? ErrorCode = null, string? PackageName = null, string? PackageFullName = null,
    string? RepairMethod = null, string? ProcessExitCode = null);

internal sealed class SysprepArtifactStore(SysprepPaths paths)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public void WriteLog(string runId, string fileName, string content)
    {
        var directory = Path.Combine(paths.ApplicationDirectory, "logs", runId);
        Directory.CreateDirectory(directory);
        WriteAtomically(Path.Combine(directory, fileName), content);
    }

    public void AppendHistory(SysprepHistoryEntry entry)
    {
        var directory = Path.Combine(paths.ApplicationDirectory, "logs");
        Directory.CreateDirectory(directory);
        using var historyLock = new FileStream(Path.Combine(directory, ".history.lock"), FileMode.OpenOrCreate,
            FileAccess.Write, FileShare.None);
        var path = Path.Combine(paths.ApplicationDirectory, "history.json");
        var history = File.Exists(path)
            ? JsonNode.Parse(File.ReadAllText(path)) as JsonArray ?? throw new JsonException("history.json must contain an array.")
            : new JsonArray();
        history.Add(JsonSerializer.SerializeToNode(entry));
        WriteAtomically(path, history.ToJsonString(JsonOptions));
    }

    private static void WriteAtomically(string path, string content)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporary, content);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
