using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal interface IEfsService
{
    Task<CheckResult> GetStatusAsync(CancellationToken cancellationToken = default);
}

internal sealed class EfsService(SysprepPaths paths, IWindowsProcessRunner processes, TimeSpan? searchTimeout = null) : IEfsService
{
    public async Task<CheckResult> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        using var search = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        search.CancelAfter(searchTimeout ?? TimeSpan.FromMinutes(15));
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding((int)GetOEMCP());
        var start = new ProcessStartInfo(Path.Combine(paths.SystemDirectory, "cipher.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = encoding,
            StandardErrorEncoding = encoding
        };
        // /n is essential: /u without /n can update EFS keys.
        start.ArgumentList.Add("/u");
        start.ArgumentList.Add("/n");
        start.ArgumentList.Add("/h");

        try
        {
            var process = await processes.RunAsync(start, search.Token).ConfigureAwait(false);
            var result = Evaluate(process);
            return process.WasCanceled ? AddInterruptionMessage(result, cancellationToken) : result;
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested)
        {
            return AddInterruptionMessage(new(CheckState.Unknown), cancellationToken);
        }
    }

    private static CheckResult AddInterruptionMessage(CheckResult result, CancellationToken cancellationToken)
    {
        var message = cancellationToken.IsCancellationRequested
            ? "EFS 暗号化ファイルの検索を中断しました。"
            : "EFS 暗号化ファイルの検索が制限時間に達しました。";
        return result.State == CheckState.NeedsAction
            ? result with { Detail = $"{message}{Environment.NewLine}{result.Detail}" }
            : new(CheckState.Unknown, $"{message}検索結果は確認不能です。必要に応じて再検索してください。");
    }

    internal static CheckResult Evaluate(WindowsProcessResult process)
    {
        var encryptedPaths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var unexpectedOutput = false;
        var recognizedHeader = false;
        using var reader = new StringReader(process.Output);
        while (reader.ReadLine() is { } line)
        {
            var text = line.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (text.StartsWith("E ", StringComparison.OrdinalIgnoreCase))
            {
                text = text[2..].TrimStart();
            }

            var path = text.Trim('"');
            if (Path.IsPathFullyQualified(path))
            {
                encryptedPaths.Add(path);
            }
            else if (IsResultHeader(text))
            {
                recognizedHeader = true;
            }
            else
            {
                unexpectedOutput = true;
            }
        }

        var incomplete = process.WasCanceled || process.ExitCode != 0 || !string.IsNullOrWhiteSpace(process.ErrorOutput) || unexpectedOutput;
        if (encryptedPaths.Count > 0)
        {
            var detail = $"EFS 暗号化ファイル・フォルダーが {encryptedPaths.Count} 件見つかりました。Sysprep 後にアクセスできなくなる可能性があります。暗号化したユーザーで確認・解除し、再検索してください。"
                + Environment.NewLine + string.Join(Environment.NewLine, encryptedPaths);
            if (incomplete)
            {
                detail += Environment.NewLine + "検索結果の一部を確認できませんでした。";
            }

            return new(CheckState.NeedsAction, detail);
        }

        return !incomplete && recognizedHeader ? new(CheckState.Confirmed)
            : new(CheckState.Unknown, "EFS 暗号化ファイルの検索結果を確認できませんでした。アクセス権限を確認し、再検索してください。"
                + (process.ExitCode != 0 ? $"（終了コード: 0x{process.ExitCode:X8}）" : ""));
    }

    private static bool IsResultHeader(string line)
    {
        // Match the result heading, not a diagnostic line sharing some of its words.
        return string.Equals(line, "Encrypted File(s) on your system:", StringComparison.OrdinalIgnoreCase)
            || string.Equals(line, "このシステムの暗号化されたファイル:", StringComparison.Ordinal)
            || string.Equals(line, "このシステムの暗号化されたファイル：", StringComparison.Ordinal);
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint GetOEMCP();
}
