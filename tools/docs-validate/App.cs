using DocsValidate.Cli;

namespace DocsValidate;

/// <summary>Command dispatch. Exit codes: 0 pass, 1 new failures, 2 tool or harness error.</summary>
public static class App
{
    public const string Usage = """
        docs-validate: compiles and checks the code snippets in the documentation.

        Usage: docs-validate <command> [options]

        Commands:
          snippets            Compile every csharp block and syntax-check json blocks against the real library
          banned              Check for banned (removed or incorrect) API patterns in docs code fences   [not implemented yet]
          links               Check internal links and anchors with lychee                               [not implemented yet]
          all                 Run snippets, banned and links, and print a combined summary              [not implemented yet]
          harness --check     Build every harness fixture with the source generator and list the accessors

        Options for snippets:
          --list                    Only list the extracted fenced blocks by language
          --paths <p> [<p> ...]     Scan these files or directories instead of docs/**, README.md and .kiro/steering/*.md
          --fixture-dir <dir>       Fixture directory (default: Fixtures next to the tool)
          --results <file>          Results JSON (default: tools/docs-validate/out/snippets-results.json)
          --allowlist <file>        Allowlist (default: tools/docs-validate/allowlist/snippets.json)
          --strict-usings           Only the SDK's ImplicitUsings are in scope; snippets must bring their own usings
          --update-allowlist        Rewrite the allowlist from this run (the only writer; CI never uses it)
          --fail-on-stale           Also fail when allowlist entries no longer fail
          --show-new <n>            How many new failures to print (default 40)
          --parallelism <n>         Compile with n threads (default: processor count)
          --root <dir>              Repository root (default: found from the working directory)

        Exit codes: 0 pass, 1 new failures, 2 tool or harness error.
        """;

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        try
        {
            var options = Options.Parse(args);
            if (options.Has("--help") || options.Has("-h") || options.Command == "help")
            {
                output.WriteLine(Usage);
                return 0;
            }
            if (options.Command == null)
            {
                output.WriteLine(Usage);
                return 2;
            }

            switch (options.Command)
            {
                case "snippets":
                    return SnippetsCommand.Run(SnippetsRequest.FromOptions(options), output);
                case "harness":
                    if (!options.Has("--check")) throw new DocsToolException("harness needs --check");
                    return HarnessCommand.Check(options.Get("--fixture-dir"), output);
                case "banned" or "links" or "all":
                    throw new DocsToolException($"Command '{options.Command}' is not implemented yet.");
                default:
                    throw new DocsToolException($"Unknown command '{options.Command}'. Use --help.");
            }
        }
        catch (DocsToolException e)
        {
            error.WriteLine("error: " + e.Message);
            return 2;
        }
    }
}
