using System.Windows.Input;
using SysprepHelper.Models;

namespace SysprepHelper.ViewModels;

internal sealed record CheckRow(
    string Title,
    CheckResult Result,
    bool IsSatisfied,
    string? ActionLabel = null,
    ICommand? Action = null,
    bool IsRequired = true);
