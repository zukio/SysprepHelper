using System;
using System.Runtime.InteropServices;

namespace SysprepHelper.Services;

internal static class ComDispatch
{
    public static T Read<T>(Type type, Func<dynamic, T> read)
    {
        var instance = Activator.CreateInstance(type)
            ?? throw new InvalidOperationException($"Could not create the COM object {type.GUID}.");
        try
        {
            return read(instance);
        }
        finally
        {
            Marshal.ReleaseComObject(instance);
        }
    }
}
