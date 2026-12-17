// Compatibility shims for using modern C# syntax while targeting .NET Framework 4.8.
// Types that newer compilers expect from .NET 5+ but that do not exist in net48.

namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit
    {
    }
}
