using System.Globalization;
using System.Runtime.CompilerServices;

namespace SysprepHelper.Tests;

internal static class TestCulture
{
    // Existing regression tests assert Japanese operator messages.
    [ModuleInitializer]
    internal static void Initialize() =>
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("ja-JP");
}
