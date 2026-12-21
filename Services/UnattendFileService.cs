using SysprepHelper.Resources;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Xml;
using System.Xml.Linq;
using SysprepHelper.Models;

namespace SysprepHelper.Services;

internal sealed class UnattendFileService(SysprepPaths paths)
{
    private const string FilePrefix = "unattend-";
    private const string FileExtension = ".xml";
    private static readonly XNamespace Unattend = "urn:schemas-microsoft-com:unattend";

    public string? CleanupStaleFiles()
    {
        var directory = paths.GeneratedAnswersDirectory;
        try
        {
            using var lease = OpenLease(directory);
            var cleaned = true;
            foreach (var path in Directory.EnumerateFiles(directory, $"{FilePrefix}*{FileExtension}"))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (string.Equals(Path.GetExtension(path), FileExtension, StringComparison.OrdinalIgnoreCase)
                    && name.StartsWith(FilePrefix, StringComparison.Ordinal)
                    && Guid.TryParseExact(name[FilePrefix.Length..], "N", out _))
                {
                    cleaned &= TryDelete(path);
                }
            }

            return cleaned ? null : Strings.Format(Strings.CleanupStaleFailed, directory);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception error) when (IsFileError(error))
        {
            return Strings.Format(Strings.CleanupStaleUnknown, directory);
        }
    }

    public GeneratedUnattend Prepare(LocalAccountCredentials credentials)
    {
        XDocument document;
        XElement secret;
        try
        {
            using var reader = XmlReader.Create(paths.AnswerTemplate, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            document = XDocument.Load(reader);
            var account = document.Root?.Elements(Unattend + "settings")
                .Where(settings => (string?)settings.Attribute("pass") == "oobeSystem")
                .Elements(Unattend + "component")
                .Where(component => (string?)component.Attribute("name") == "Microsoft-Windows-Shell-Setup")
                .Elements(Unattend + "UserAccounts").Elements(Unattend + "LocalAccounts")
                .Elements(Unattend + "LocalAccount").SingleOrDefault();
            var userName = account?.Element(Unattend + "Name");
            var password = account?.Element(Unattend + "Password");
            var value = password?.Element(Unattend + "Value");
            var plainText = password?.Element(Unattend + "PlainText");
            if (userName is null || value is null || plainText is null
                || !string.IsNullOrWhiteSpace(userName.Value) || !string.IsNullOrWhiteSpace(value.Value))
            {
                throw new InvalidOperationException();
            }

            userName.Value = credentials.UserName;
            plainText.Value = "true";
            secret = value;
        }
        catch (Exception error) when (IsFileError(error) || error is XmlException or InvalidOperationException)
        {
            throw new UnattendPreparationException(
                Strings.TemplateUnreadable);
        }

        FileStream? lease = null;
        string? created = null;
        try
        {
            var directory = paths.GeneratedAnswersDirectory;
            Directory.CreateDirectory(directory);
            lease = OpenLease(directory);
            var path = Path.Combine(directory, $"{FilePrefix}{Guid.NewGuid():N}{FileExtension}");
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created = path;
            var buffer = Marshal.SecureStringToBSTR(credentials.Password);
            try
            {
                secret.Value = Marshal.PtrToStringBSTR(buffer);
                document.Save(output);
            }
            finally
            {
                secret.Value = "";
                Marshal.ZeroFreeBSTR(buffer);
            }

            return new(path, lease);
        }
        catch (Exception error) when (IsFileError(error) || error is XmlException or ArgumentException or InvalidOperationException)
        {
            var warning = created is not null && !TryDelete(created) ? Strings.Format(Strings.DeleteGeneratedFileWarning, created) : "";
            lease?.Dispose();
            throw new UnattendPreparationException(Strings.Format(Strings.GenerateAnswerFailed, warning));
        }
    }

    private static FileStream OpenLease(string directory)
    {
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException("The generated-answer directory is a reparse point.");
        }

        return new(Path.Combine(directory, ".unattend.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
    }

    internal static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception error) when (IsFileError(error))
        {
            return false;
        }
    }

    private static bool IsFileError(Exception error) => error is IOException or UnauthorizedAccessException or SecurityException;
}

internal sealed class GeneratedUnattend(string path, FileStream lease)
{
    public string Path { get; } = path;

    public string? Cleanup()
    {
        try
        {
            return UnattendFileService.TryDelete(Path) ? null : Strings.Format(Strings.DeleteAnswerManually, Path);
        }
        finally
        {
            lease.Dispose();
        }
    }
}

internal sealed class UnattendPreparationException(string message) : Exception(message);
