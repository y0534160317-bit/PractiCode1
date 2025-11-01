//p1 bundle --output bundleFile.txt;,

using System;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

var languageOption = new Option<string>(
    aliases: new[] { "--language", "-l" },
    description: "Programming language/extension to include (e.g. cs, js, py) or 'all'")
{ IsRequired = true };

var outputOption = new Option<string>(
    aliases: new[] { "--output", "-o" },
    description: "Output bundle file path (file name or full path)")
{ IsRequired = true };

var noteOption = new Option<bool>(
    aliases: new[] { "--note", "-n" },
    getDefaultValue: () => false,
    description: "Include source file path as a comment in the bundle");

var sortOption = new Option<string>(
    aliases: new[] { "--sort", "-s" },
    getDefaultValue: () => "name",
    description: "Sort order: 'name' (default) or 'type'");

var removeEmptyLinesOption = new Option<bool>(
    aliases: new[] { "--remove-empty-lines", "-r" },
    getDefaultValue: () => false,
    description: "Remove empty lines from source files before bundling");

var authorOption = new Option<string>(
    aliases: new[] { "--author", "-a" },
    description: "Author name to include at the top of the bundle");

var bundleCommand = new Command("bundle", "Bundle multiple source files into one")
{
    languageOption,
    outputOption,
    noteOption,
    sortOption,
    removeEmptyLinesOption,
    authorOption
};

bundleCommand.SetHandler((string language, string output, bool note, string sort, bool removeEmptyLines, string author) =>
{
    try
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            Console.Error.WriteLine("Error: --language is required.");
            return;
        }

        sort = sort?.ToLowerInvariant() ?? "name";
        if (sort != "name" && sort != "type")
        {
            Console.Error.WriteLine("Error: --sort must be 'name' or 'type'.")
;
            return;
        }

        var cwd = Directory.GetCurrentDirectory();

        // Determine search pattern(s)
        string[] files;
        if (string.Equals(language, "all", StringComparison.OrdinalIgnoreCase))
        {
            files = Directory.GetFiles(cwd, "*.*", SearchOption.AllDirectories);
        }
        else
        {
            // treat language as extension (allow both "cs" and ".cs")
            var ext = language.StartsWith(".") ? language : "." + language;
            files = Directory.GetFiles(cwd, "*" + ext, SearchOption.AllDirectories);
        }

        // Exclude bin/debug folders and non-code helper files
        files = files
            .Where(f =>
            {
                var lower = f.ToLowerInvariant();
                if (lower.Contains(Path.DirectorySeparatorChar + "bin") || lower.Contains(Path.DirectorySeparatorChar + "debug")|| lower.Contains(Path.DirectorySeparatorChar + "vsidx"))
                    return false;
                var fileName = Path.GetFileName(f);
                // skip the bundle output itself if it's inside cwd
                if (string.Equals(Path.GetFullPath(f), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
                    return false;
                return true;
            })
            .ToArray();

        if (!files.Any())
        {
            Console.WriteLine("No files found matching the given language.");
            return;
        }

        // Sort
        var filesEnumerable = files.AsEnumerable();
        if (sort == "type")
            filesEnumerable = filesEnumerable.OrderBy(Path.GetExtension).ThenBy(Path.GetFileName);
        else
            filesEnumerable = filesEnumerable.OrderBy(Path.GetFileName);

        // Ensure output directory exists
        var outFull = Path.GetFullPath(output);
        var outDir = Path.GetDirectoryName(outFull);
        if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
        {
            try
            {
                Directory.CreateDirectory(outDir);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Cannot create output directory '{outDir}': {ex.Message}");
                return;
            }
        }

        using (var writer = new StreamWriter(outFull))
        {
            if (!string.IsNullOrWhiteSpace(author))
            {
                writer.WriteLine($"// Author: {author}");
            }

            if (note)
            {
                writer.WriteLine($"// Bundled from {filesEnumerable.Count()} file(s)");
            }

            foreach (var file in filesEnumerable)
            {
                var content = File.ReadAllText(file);

                if (removeEmptyLines)
                {
                    content = string.Join(Environment.NewLine,
                        content.Split(new[] { Environment.NewLine }, StringSplitOptions.None)
                               .Where(line => !string.IsNullOrWhiteSpace(line)));
                }

                writer.WriteLine(content);

                if (note)
                {
                    var relative = Path.GetRelativePath(cwd, file).Replace('\\', '/');
                    writer.WriteLine($"// Source: {relative}");
                }

                // optional separator for readability
                writer.WriteLine();
            }
        }

        Console.WriteLine($"Bundle created successfully at: {outFull}");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Error: {ex.Message}");
    }

}, languageOption, outputOption, noteOption, sortOption, removeEmptyLinesOption, authorOption);

var createRspCommand = new Command("create-rsp", "Create a response (.rsp) file that runs the bundle command");

createRspCommand.SetHandler(() =>
{
    Console.Write("Enter language (e.g. cs, js or 'all'): ");
    var language = Console.ReadLine()?.Trim() ?? "all";

    Console.Write("Enter output file name (e.g. bundle.txt): ");
    var output = Console.ReadLine()?.Trim() ?? "bundle.txt";

    Console.Write("Include source notes? (yes/no): ");
    var noteRaw = Console.ReadLine()?.Trim().ToLowerInvariant() ?? "no";
    var noteFlag = (noteRaw == "yes" || noteRaw == "y");

    Console.Write("Sort by name or type? (name/type): ");
    var sort = Console.ReadLine()?.Trim().ToLowerInvariant();
    if (string.IsNullOrWhiteSpace(sort)) sort = "name";
    if (sort != "name" && sort != "type") sort = "name";

    Console.Write("Remove empty lines? (yes/no): ");
    var removeRaw = Console.ReadLine()?.Trim().ToLowerInvariant() ?? "no";
    var removeFlag = (removeRaw == "yes" || removeRaw == "y");

    Console.Write("Enter author name (optional): ");
    var author = Console.ReadLine() ?? "";

    // Build the token list for the response file. quote values that may contain spaces.
    var tokens = new System.Collections.Generic.List<string>
    {
        "bundle",
        "--language", QuoteIfNeeded(language),
        "--output", QuoteIfNeeded(output),
        "--sort", QuoteIfNeeded(sort)
    };

    if (noteFlag) tokens.Add("--note");
    if (removeFlag) tokens.Add("--remove-empty-lines");
    if (!string.IsNullOrWhiteSpace(author))
    {
        tokens.Add("--author");
        tokens.Add(QuoteIfNeeded(author));
    }

    var rspContent = string.Join(" ", tokens);

    var rspFileName = "response.rsp";
    File.WriteAllText(rspFileName, rspContent);
    Console.WriteLine($"Response file created: {rspFileName}");

    static string QuoteIfNeeded(string s)
    {
        if (s.Contains(' ')) return $"\"{s.Replace("\"", "\\\"")}\"";
        return s;
    }
});

var rootCommand = new RootCommand("File bundler CLI")
{
    bundleCommand,
    createRspCommand
};

return await rootCommand.InvokeAsync(args);


