using Microsoft.CodeAnalysis;
using System.Text;

namespace Oproto.FluentDynamoDb.SourceGenerator.Utilities;

/// <summary>
/// Emits the namespace declaration of a generated file and resolves the namespace name of a symbol.
/// A type that is declared outside any namespace has the empty namespace name, and its generated code is
/// emitted without a namespace declaration, so that it lands in the same global namespace as the type.
/// </summary>
internal static class NamespaceBlock
{
    /// <summary>
    /// Gets the namespace name used by the generator models: the empty string for the global namespace.
    /// (<c>ToDisplayString()</c> of the global namespace is <c>&lt;global namespace&gt;</c>.)
    /// </summary>
    public static string GetName(INamespaceSymbol? namespaceSymbol)
    {
        return namespaceSymbol == null || namespaceSymbol.IsGlobalNamespace
            ? string.Empty
            : namespaceSymbol.ToDisplayString();
    }

    /// <summary>
    /// Opens a block-scoped namespace (<c>namespace X</c> followed by <c>{</c>). Emits nothing for the global namespace.
    /// </summary>
    public static void Open(StringBuilder sb, string? namespaceName)
    {
        if (string.IsNullOrEmpty(namespaceName))
            return;

        sb.AppendLine($"namespace {namespaceName}");
        sb.AppendLine("{");
    }

    /// <summary>
    /// Closes a namespace opened with <see cref="Open"/>. Emits nothing for the global namespace.
    /// </summary>
    public static void Close(StringBuilder sb, string? namespaceName)
    {
        if (string.IsNullOrEmpty(namespaceName))
            return;

        sb.AppendLine("}");
    }

    /// <summary>
    /// Emits a file-scoped namespace declaration (<c>namespace X;</c>). Emits nothing for the global namespace.
    /// </summary>
    public static void FileScoped(StringBuilder sb, string? namespaceName)
    {
        if (string.IsNullOrEmpty(namespaceName))
            return;

        sb.AppendLine($"namespace {namespaceName};");
    }
}
