namespace Magic.Models.TestItems
{
    /// <summary>
    /// The original item scripts declare Magic.Models.TestItems only under NETCOREAPP/NETSTANDARD.
    /// This marker ensures the namespace exists in the shim reference assembly even when a host
    /// compiles with different preprocessor symbols.
    /// </summary>
    internal static class ScriptNamespaceMarker
    {
    }
}
