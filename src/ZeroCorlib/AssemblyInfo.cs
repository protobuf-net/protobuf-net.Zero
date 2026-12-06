// No higher than any host we mean to run on: the loader refuses a reference to a newer
// System.Runtime than it has. 9.0 is the honest floor - `allows ref struct` needs a .NET 9 runtime.
[assembly: System.Reflection.AssemblyVersion("9.0.0.0")]

namespace System.Reflection
{
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class AssemblyVersionAttribute(string version) : Attribute
    {
        public string Version { get; } = version;
    }
}
