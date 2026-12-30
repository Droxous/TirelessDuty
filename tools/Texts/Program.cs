using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Lists every English text of the plugin, and compares it with the translations.
// dotnet run --project tools/Texts            says what is missing or not used any more
// dotnet run --project tools/Texts -- list    prints all texts as JSON
// dotnet run --project tools/Texts -- missing de    prints those without a German translation

// Shown by themselves, although they look like something for the program.
string[] Words =
[
    "synced", "unrestricted", "ready", "busy", "always", "off", "passed", "done", "best", "minute", "minutes", "hour", "Works", "Way", "Items", "Degree", "As", "At",
];

var root = Directory.GetCurrentDirectory();
var texts = new SortedDictionary<string, string>(StringComparer.Ordinal);
foreach (var folder in (string[])["TirelessDuty", "TirelessDuty.Core"])
{
    foreach (var file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
    {
        var name = Path.GetRelativePath(root, file);
        if (Regex.IsMatch(name, @"[\\/](bin|obj)[\\/]"))
            continue;
        foreach (var node in CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot().DescendantNodes())
        {
            var text = node switch
            {
                LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => Escape(literal.Token.ValueText),
                InterpolatedStringExpressionSyntax line => Template(line),
                _ => null,
            };
            if (text is not null && (Words.Contains(text) || IsForPeople(text, node, name)))
                texts.TryAdd(Visible(text), name);
        }
    }
}

var options = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
if (args is ["list"])
{
    Console.WriteLine(JsonSerializer.Serialize(texts, options));
    return 0;
}

var problems = 0;
foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "TirelessDuty", "Languages"), "*.json").Order())
{
    var language = Path.GetFileNameWithoutExtension(file);
    var known = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;
    var missing = texts.Keys.Where(x => !known.ContainsKey(x)).ToList();
    if (args is ["missing", var wanted])
    {
        if (wanted == language)
            Console.WriteLine(JsonSerializer.Serialize(missing, options));
        continue;
    }

    var unused = known.Keys.Where(x => !texts.ContainsKey(x)).ToList();
    var broken = known.Where(x => !Places(x.Value).IsSubsetOf(Places(x.Key)) || x.Value.Length == 0).Select(x => x.Key).ToList();
    Console.WriteLine($"{language}: {known.Count} texts, {missing.Count} missing, {unused.Count} not used, {broken.Count} with other placeholders");
    foreach (var key in broken)
        Console.WriteLine($"  placeholders: {key}");
    problems += missing.Count + unused.Count + broken.Count;
}

return problems > 0 ? 1 : 0;

static HashSet<string> Places(string text) => [.. Regex.Matches(text, @"\{\d+\}").Select(x => x.Value)];

static string Escape(string text) => text.Replace("{", "{{").Replace("}", "}}");

static string Template(InterpolatedStringExpressionSyntax line)
{
    var text = new StringBuilder();
    var index = 0;
    foreach (var part in line.Contents)
    {
        if (part is InterpolatedStringTextSyntax words)
            text.Append(Escape(words.TextToken.ValueText.Replace("{{", "{").Replace("}}", "}")));
        else
            text.Append('{').Append(index++).Append('}');
    }

    return text.ToString();
}

// Whatever follows ## is only an id.
static string Visible(string text) => (text.IndexOf("##", StringComparison.Ordinal) is >= 0 and var end ? text[..end] : text).TrimStart(' ', '\n', '.', ',', ':', ';', '(').TrimEnd();

static bool IsForPeople(string text, SyntaxNode node, string file)
{
    text = Regex.Replace(Visible(text), @"\{\d+\}", "");
    if (!Regex.IsMatch(text, "[a-z]{2}|\\ba\\b") || text.StartsWith('/') || text.StartsWith("http", StringComparison.Ordinal))
        return false;
    var isWord = !text.Trim().Contains(' ');
    // Names of windows, files, commands and calls to other plugins.
    if (isWord && (Regex.IsMatch(text, @"\w[._:/=\\]\w|^\.|^[a-z]") || !Regex.IsMatch(file, @"[\\/]UI[\\/]") && !IsShown(node)))
        return false;
    if (node.Ancestors().Any(x => x is AttributeSyntax or CaseSwitchLabelSyntax or ConstantPatternSyntax ||
            x is InvocationExpressionSyntax call && Regex.IsMatch(call.Expression.ToString(), @"(Log\.(Information|Warning|Error|Debug|Verbose)|GetIpcSubscriber|GetIpcProvider|Regex\.\w+|ProcessCommand|PushId|OpenPopup|ImRaii\.(Popup|Child|Table))$")))
        return false;
    return node.Ancestors().OfType<SwitchExpressionArmSyntax>().FirstOrDefault()?.Pattern.Span.Contains(node.Span) != true;
}

// A single word is only shown when a title or a name is made of it.
static bool IsShown(SyntaxNode node) => node.Ancestors().Any(x => x switch
{
    PropertyDeclarationSyntax property => Regex.IsMatch(property.Identifier.Text, "Title|Status|Name$|Description|Problem|Text"),
    MethodDeclarationSyntax method => Regex.IsMatch(method.Identifier.Text, "NameOf|Describe|Title|Label|RoleName"),
    AssignmentExpressionSyntax set => set.Left.ToString().EndsWith("Status", StringComparison.Ordinal),
    _ => false,
});
