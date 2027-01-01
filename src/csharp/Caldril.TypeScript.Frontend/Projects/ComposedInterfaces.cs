using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using ErrorRanges = Caldril.TypeScript.Frontend.Checking.ErrorRanges;

namespace Caldril.TypeScript.Frontend.Projects;

internal sealed record CompositionContract(ModuleTypeIdentity.Nominal Type, string? ReadProperty);

internal static class ComposedInterfaces
{
    internal const string Tag = "composes";
    internal const string ComposeSlot = "<>compose";

    internal static string? TagOf(Node declaration) =>
        MarkerTags.Documented(declaration).FirstOrDefault(static tag => tag.Name == Tag)?.Text;

    // The eligibility slot's value (03-profile.md section 8.6): the constructor chain is implicit and
    // parameterless, every class of the chain is declared in this project, and the only instance field
    // is the stable, public, readonly read property, whose initializer reads no shared constant (an
    // array or object a module constant holds: `const` fixes the binding, not the contents).
    internal static string? CompositionRefusal(CompositionClassFacts classes, Node declaration, CompositionContract contract)
    {
        if (classes.LocalChain(declaration) is not { } chain)
            return "one of its base classes comes from another project";
        if (classes.Of(chain) is not { } facts)
            return "it or a base class has an accessor";
        if (!facts.ImplicitParameterlessConstruction)
            return "it or a base class has a constructor, and it is made without one";
        if (facts.InstanceFields.FirstOrDefault(f => f.Name != contract.ReadProperty) is { } extra)
            return contract.ReadProperty is null ? $"it has the instance field '{extra.Name}', and '{contract.Type.Name}' has no read property"
                : $"it has the instance field '{extra.Name}', and only '{contract.ReadProperty}' can be read when the program is built";
        foreach (var field in facts.InstanceFields)
        {
            if (!field.Public || !field.Readonly)
                return $"'{contract.ReadProperty}' has to be a public 'readonly' field whose value is written in the class, without anything that runs";
            if (!field.Stable)
                return $"the value of '{contract.ReadProperty}' has to be written in the class, without anything that runs";
            if (field.Shared)
                return $"the value of '{contract.ReadProperty}' reads a constant that others can change. Write the value in the class";
        }
        return null;
    }

    internal static void ReportIneligible(ProjectLayout layout, SourceSpans spans, DiagnosticBag diagnostics, Node call,
        Symbol generator, Node declaration, string display, string reason)
    {
        var data = new CompositionDiagnosticData(generator.Name, CompositionLocation(layout, spans, declaration), display, reason, []);
        diagnostics.Report(Diagnostic.Error(DiagnosticCode.HirLoweringError, spans.Of(call), CompositionMessage(data, warning: false)).Refused(Refusals.CompositionEligibility) with { Data = data });
    }

    // Only a straight-line top-level call is guaranteed to run when its file
    // executes successfully. Leave guarded calls (including literal false)
    // and calls inside functions to the runtime eligibility slot.
    internal static bool IsUnguardedComposition(Node call)
    {
        var expression = call;
        while (expression.Parent is { Kind: Kind.ParenthesizedExpression or Kind.AwaitExpression } wrapper)
            expression = wrapper;
        return expression.Parent is { Kind: Kind.ExpressionStatement, Parent.Kind: Kind.SourceFile } ||
            expression.Parent is { Kind: Kind.VariableDeclaration, Parent.Parent: { Kind: Kind.VariableStatement, Parent.Kind: Kind.SourceFile } } declaration &&
            declaration.Initializer() == expression;
    }

    // CMP-SOURCE-009(5)
    internal static CompositionDeclaration? CompositionLocation(ProjectLayout layout, SourceSpans spans, Node declaration)
    {
        if (layout.FileOf(declaration) is not { } source)
            return null;
        var (line, column) = ErrorRanges.GetLineAndCharacterOfPosition(source.File, spans.Start(declaration));
        return new(source.Path, line + 1, column + 1);
    }

    internal static string CompositionMessage(CompositionDiagnosticData data, bool warning, bool projectScoped = false)
    {
        var location = warning && data.Declaration is { } declaration ? $" ({declaration.Path}:{declaration.Line})" : "";
        var route = data.Route.IsEmpty ? "" : " via " + string.Join(" via ", data.Route);
        var qualification = projectScoped ? " (the call resolves to that implementation in this project)" : "";
        return $"The class '{data.Class}'{location} cannot be given to '{data.Contract}'{route}{qualification}: {data.Reason}.";
    }
}
