namespace DocsValidate;

/// <summary>A tool or configuration error (exit code 2), as opposed to a docs failure (exit code 1).</summary>
public sealed class DocsToolException : Exception
{
    public DocsToolException(string message) : base(message) { }
}
