// netstandard2.0 predates init accessors; records need this marker type.
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}
