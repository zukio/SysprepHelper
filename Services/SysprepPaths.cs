using System.IO;

namespace SysprepHelper.Services;

internal sealed record SysprepPaths(string ApplicationDirectory, string SystemDirectory)
{
    public string AnswerTemplate => Path.Combine(ApplicationDirectory, "unattend.template.xml");
    public string GeneratedAnswersDirectory => Path.Combine(ApplicationDirectory, ".sysprephelper");
    public string SysprepDirectory => Path.Combine(SystemDirectory, "Sysprep");
    public string PantherDirectory => Path.Combine(SysprepDirectory, "Panther");
    public string PowerShell => Path.Combine(SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
}
