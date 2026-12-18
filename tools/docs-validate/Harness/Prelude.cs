using System.Text;

namespace DocsValidate.Harness;

/// <summary>
/// Names and generated text shared by the harness and the snippet compiler. The prelude variables themselves
/// (<c>client</c>, <c>table</c>, <c>userId</c>, ...) are static fields on <c>DocsHarness.PreludeBase</c>, declared in
/// each fixture's <c>Prelude.cs</c>. Snippet wrapper classes derive from it, so a snippet's own locals and
/// members shadow them.
/// </summary>
public static class Prelude
{
    public const string HarnessNamespace = "DocsHarness";
    public const string BaseClass = "global::DocsHarness.PreludeBase";
    public const string SnippetAssemblyName = "DocSnippet";

    /// <summary>The usings an SDK-style project gets from ImplicitUsings (Microsoft.NET.Sdk).</summary>
    public static readonly string[] ImplicitUsings =
    {
        "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks",
    };

    /// <summary>Extra usings in lenient mode, in addition to every public Oproto.FluentDynamoDb.* namespace.</summary>
    public static readonly string[] LenientUsings = { "Amazon.DynamoDBv2", "Amazon.DynamoDBv2.Model" };

    public static string GlobalUsings(bool strict, IEnumerable<string> libraryNamespaces)
    {
        var sb = new StringBuilder();
        foreach (var u in ImplicitUsings) sb.Append("global using ").Append(u).Append(";\n");
        sb.Append("global using ").Append(HarnessNamespace).Append(";\n");
        if (!strict)
        {
            foreach (var u in LenientUsings) sb.Append("global using ").Append(u).Append(";\n");
            foreach (var u in libraryNamespaces) sb.Append("global using ").Append(u).Append(";\n");
        }
        return sb.ToString();
    }

    /// <summary>Usings the fixtures themselves are compiled with (always lenient, fixtures are our code).</summary>
    public static string FixtureGlobalUsings(IEnumerable<string> libraryNamespaces)
    {
        var sb = new StringBuilder();
        foreach (var u in ImplicitUsings.Concat(LenientUsings).Concat(libraryNamespaces)) sb.Append("global using ").Append(u).Append(";\n");
        return sb.ToString();
    }
}
