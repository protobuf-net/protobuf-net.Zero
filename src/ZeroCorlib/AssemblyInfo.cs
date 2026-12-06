// The assembly version is pinned to 9.0 by this folder's version.json (nbgv writes the attribute).

namespace System.Reflection
{
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class AssemblyVersionAttribute(string version) : Attribute
    {
        public string Version { get; } = version;
    }

    // ...and these two so that Nerdbank.GitVersioning's generated attributes compile in zero libraries
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class AssemblyFileVersionAttribute(string version) : Attribute
    {
        public string Version { get; } = version;
    }

    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class AssemblyInformationalVersionAttribute(string informationalVersion) : Attribute
    {
        public string InformationalVersion { get; } = informationalVersion;
    }
}
