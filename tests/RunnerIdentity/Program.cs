// SPDX-License-Identifier: GPL-2.0-only
using AmericasLauncher.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var builtIns = typeof(RunnerIds).GetFields()
    .Where(field => field.IsLiteral && field.FieldType == typeof(string))
    .ToDictionary(field => (string)field.GetRawConstantValue()!, field => field.Name, StringComparer.OrdinalIgnoreCase);

var source = LauncherDirectory();
var files = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
    .Select(path => Path.GetRelativePath(source, path))
    .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"));
var trees = files.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(source, path)), path: path));
// Resolve Id against its declaring type. Mods, packages and runners can all have
// an Id, and a mod or folder name can legitimately match a built-in runner ID.
var compilation = CSharpCompilation.Create("RunnerIdentity", trees,
    [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
if (compilation.GetTypeByMetadataName("AmericasLauncher.Models.RunnerProfile") == null)
    throw new InvalidOperationException("Could not find the launcher's RunnerProfile source.");

CheckRule();
int errors = 0;
foreach (var tree in compilation.SyntaxTrees)
{
    foreach (var literal in Violations(compilation, tree))
    {
        var position = literal.GetLocation().GetLineSpan().StartLinePosition;
        var field = builtIns[literal.Token.ValueText];
        Console.Error.WriteLine($"src/AmericasLauncher/{tree.FilePath}({position.Line + 1},{position.Character + 1}): " +
            $"error AL001: Use RunnerIds.{field} instead of {literal} when comparing runner IDs.");
        errors++;
    }
}
return errors == 0 ? 0 : 1;

static string LauncherDirectory()
{
    for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
    {
        var path = Path.Combine(directory.FullName, "src", "AmericasLauncher");
        if (File.Exists(Path.Combine(path, "AmericasLauncher.csproj"))) return path;
    }
    throw new DirectoryNotFoundException("Run RunnerIdentity from a build inside the launcher repository.");
}

IEnumerable<LiteralExpressionSyntax> Violations(CSharpCompilation project, SyntaxTree tree)
{
    var model = project.GetSemanticModel(tree);
    foreach (var literal in tree.GetRoot().DescendantNodes().OfType<LiteralExpressionSyntax>())
    {
        if (!literal.IsKind(SyntaxKind.StringLiteralExpression) || !builtIns.ContainsKey(literal.Token.ValueText))
            continue;

        if (ComparedWith(literal).Any(operand => IsRunnerId(model, operand))) yield return literal;
    }
}

static bool IsRunnerId(SemanticModel model, ExpressionSyntax operand)
{
    while (operand is ParenthesizedExpressionSyntax nested) operand = nested.Expression;
    if (operand is IdentifierNameSyntax { Identifier.ValueText: "runnerId" }
        or MemberAccessExpressionSyntax { Name.Identifier.ValueText: "RunnerId" }) return true;

    if (operand is ConditionalAccessExpressionSyntax conditional) operand = conditional.WhenNotNull;
    return model.GetSymbolInfo(operand).Symbol is IPropertySymbol
        { Name: "Id", ContainingType.Name: "RunnerProfile" or "RunnerDefinition" or "BuiltInRunner" };
}

static IEnumerable<ExpressionSyntax> ComparedWith(LiteralExpressionSyntax literal)
{
    ExpressionSyntax value = literal;
    while (value.Parent is ParenthesizedExpressionSyntax nested) value = nested;
    if (value.Parent is BinaryExpressionSyntax binary
        && (binary.IsKind(SyntaxKind.EqualsExpression) || binary.IsKind(SyntaxKind.NotEqualsExpression)))
        yield return binary.Left == value ? binary.Right : binary.Left;

    if (value.Parent is ConstantPatternSyntax pattern)
    {
        var parent = pattern.Ancestors().First(node => node is not PatternSyntax);
        if (parent is IsPatternExpressionSyntax test) yield return test.Expression;
        if (parent is SwitchExpressionArmSyntax { Parent: SwitchExpressionSyntax arms }) yield return arms.GoverningExpression;
    }
    if (value.Parent is CaseSwitchLabelSyntax { Parent.Parent: SwitchStatementSyntax statement })
        yield return statement.Expression;

    // Both string.Equals(id, literal) and id.Equals(literal) compare arguments.
    var call = value.Parent switch
    {
        ArgumentSyntax argument => argument.Parent?.Parent as InvocationExpressionSyntax,
        MemberAccessExpressionSyntax member => member.Parent as InvocationExpressionSyntax,
        _ => null
    };
    if (call?.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Equals" } equals)
    {
        yield return equals.Expression;
        foreach (var argument in call.ArgumentList.Arguments) yield return argument.Expression;
    }
}

void CheckRule()
{
    var fixture = CSharpSyntaxTree.ParseText("""
        using AmericasLauncher.Models;
        class Example
        {
            bool Check(RunnerProfile profile, string runnerId, Example mod) =>
                profile.Id == "vodka" ||
                "VODKA" != profile.Definition.Id ||
                runnerId is "darner" or "foxhound" ||
                string.Equals(profile.Id, "vodka-rdna") ||
                profile.Id.Equals("lmb") ||
                "sandbar".Equals(profile.Id) ||
                profile?.Id == ("minixs") ||
                profile.Id == RunnerIds.Vodka ||
                mod.Id == "vodka" ||
                profile.Name == "Vodka"; // profile.Id == "vodka"
            string Id => "vodka";
            bool UsesPanel(RunnerProfile profile) => profile.Id switch { "cnf-amd" => true, _ => false };
        }
        """);
    var found = Violations(compilation.AddSyntaxTrees(fixture), fixture).Select(literal => literal.Token.ValueText);
    if (!found.SequenceEqual(["vodka", "VODKA", "darner", "foxhound", "vodka-rdna", "lmb", "sandbar", "minixs", "cnf-amd"]))
        throw new InvalidOperationException("AL001 did not distinguish runner IDs from names and unrelated IDs.");
}
