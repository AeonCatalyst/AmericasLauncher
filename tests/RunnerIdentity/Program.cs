// SPDX-License-Identifier: GPL-2.0-only
using AmericasLauncher.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var idFields = typeof(RunnerIds).GetFields()
    .Where(field => field.IsLiteral && field.FieldType == typeof(string))
    .ToDictionary(field => (string)field.GetRawConstantValue()!, field => field.Name, StringComparer.OrdinalIgnoreCase);

var titles = idFields.Keys.Select(BuiltInRunners.TitleFor).ToHashSet(StringComparer.OrdinalIgnoreCase);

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

CheckRules();
int errors = 0;
foreach (var tree in compilation.SyntaxTrees)
{
    foreach (var violation in Violations(compilation, tree))
    {
        var position = violation.Expression.GetLocation().GetLineSpan().StartLinePosition;
        Console.Error.WriteLine($"src/AmericasLauncher/{tree.FilePath}({position.Line + 1},{position.Character + 1}): " +
            $"error {violation.Rule}: {violation.Message}");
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

IEnumerable<Violation> Violations(CSharpCompilation project, SyntaxTree tree)
{
    var model = project.GetSemanticModel(tree);
    foreach (var node in tree.GetRoot().DescendantNodes())
    {
        if (node is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
        {
            var text = literal.Token.ValueText;
            if (idFields.TryGetValue(text, out var field) && ComparedWith(literal).Any(IsRunnerId))
                yield return new("AL001", literal, $"Use RunnerIds.{field} instead of {literal} when comparing runner IDs.");

            if (titles.Contains(text) && ComparedWith(literal).Any(IsRunnerName))
                yield return DisplayNameViolation(literal);
        }
        else if (node is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Title" } title
            && ComparedWith(title).Any(IsRunnerName)
            && model.GetSymbolInfo(title.Expression).Symbol is IFieldSymbol { ContainingType.Name: "BuiltInRunners" })
        {
            // Using the catalog avoids a hardcoded string, but a custom runner can still have the same title.
            yield return DisplayNameViolation(title);
        }
    }

    bool IsRunnerId(ExpressionSyntax operand)
    {
        operand = Unwrap(operand);
        if (operand is IdentifierNameSyntax { Identifier.ValueText: "runnerId" }
            or MemberAccessExpressionSyntax { Name.Identifier.ValueText: "RunnerId" }) return true;

        return model.GetSymbolInfo(operand).Symbol is IPropertySymbol
            { Name: "Id", ContainingType.Name: "RunnerProfile" or "RunnerDefinition" or "BuiltInRunner" };
    }

    bool IsRunnerName(ExpressionSyntax operand)
    {
        var property = model.GetSymbolInfo(Unwrap(operand)).Symbol as IPropertySymbol;
        return property is { Name: "DisplayName" or "Name", ContainingType.Name: "RunnerProfile" }
            or { Name: "Title", ContainingType.Name: "RunnerCard" or "BuiltInRunner" };
    }
}

static ExpressionSyntax Unwrap(ExpressionSyntax operand)
{
    while (operand is ParenthesizedExpressionSyntax nested) operand = nested.Expression;
    return operand is ConditionalAccessExpressionSyntax conditional ? conditional.WhenNotNull : operand;
}

static Violation DisplayNameViolation(ExpressionSyntax name) =>
    new("AL002", name, "Runner names are not unique. Compare the runner ID with a RunnerIds constant.");

static IEnumerable<ExpressionSyntax> ComparedWith(ExpressionSyntax value)
{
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
        if (equals.Expression != value) yield return equals.Expression;
        foreach (var argument in call.ArgumentList.Arguments)
            if (argument.Expression != value) yield return argument.Expression;
    }
}

void CheckRules()
{
    Check("profile.Id == \"vodka\"", "AL001");
    Check("\"VODKA\" != profile.Definition.Id", "AL001");
    Check("runnerId is \"darner\" or \"foxhound\"", "AL001", "AL001");
    Check("string.Equals(profile.Id, \"vodka-rdna\")", "AL001");
    Check("profile.Id.Equals(\"lmb\")", "AL001");
    Check("\"sandbar\".Equals(profile.Id)", "AL001");
    Check("profile?.Id == (\"minixs\")", "AL001");
    Check("profile.Id switch { \"cnf-amd\" => true, _ => false }", "AL001");

    Check($"profile.DisplayName == {TitleLiteral(BuiltInRunners.Vodka)}", "AL002");
    Check($"{TitleLiteral(BuiltInRunners.Darner)} != card.Title", "AL002");
    Check($"card?.Title is {TitleLiteral(BuiltInRunners.Bogdy)}", "AL002");
    Check("card.Title == BuiltInRunners.Darner.Title", "AL002");
    Check("string.Equals(profile.Name, BuiltInRunners.Lmb.Title)", "AL002");
    Check("BuiltInRunners.Vodka.Title.Equals(card.Title)", "AL002");

    Check("profile.Id == RunnerIds.Vodka");
    Check("card.Definition.Id == BuiltInRunners.Darner.Id");
    Check("string.IsNullOrEmpty(profile.DisplayName)");
    Check("card.Title == mod.Title");
    Check("mod.Title.Equals(BuiltInRunners.Darner.Title)");
    Check("mod.Title == \"Darner\" || mod.Id == \"vodka\"");
    Check("true /* profile.Id == \"vodka\" */");

    static string TitleLiteral(BuiltInRunner runner) => SymbolDisplay.FormatLiteral(runner.Title, quote: true);

    void Check(string expression, params string[] expected)
    {
        var fixture = CSharpSyntaxTree.ParseText($$"""
            using AmericasLauncher.Models;
            class Example
            {
                string Id => "vodka";
                string Title => "Darner";
                string Caption(RunnerCard card) => card.Title;
                bool Test(RunnerProfile profile, string runnerId, RunnerCard card, Example mod) => {{expression}};
            }
            """);
        var found = Violations(compilation.AddSyntaxTrees(fixture), fixture).Select(v => v.Rule).ToArray();
        if (!found.SequenceEqual(expected))
            throw new InvalidOperationException(
                $"{expression}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", found)}].");
    }
}

internal sealed record Violation(string Rule, ExpressionSyntax Expression, string Message);
