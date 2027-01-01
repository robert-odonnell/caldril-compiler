using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Core;

namespace Caldril.Backend.Verification;

// spec: CMP-IR-002
// The IR verifier: the gate every executable program passes before the backend lowers any of it,
// whichever frontend built it. It succeeds MIR verification (CMP-MIR-VERIFY) as the compiler's check that what reaches emission
// holds every invariant emission assumes, and it does not trust frontend typing: a program it
// refuses is a defect of the frontend that built it, raised as an internal compiler error and
// never published as a diagnostic.
//
// It is total and changes nothing: it walks the whole program and reports every violation it
// finds, up to the caller's budget, each with the rule and clause it breaks and the function it is
// in. Its rules, each a CMP-IR rule:
//   - known node kinds (IrRules.NodeKinds);
//   - program structure: indices, local slots, types, spans (ProgramStructure);
//   - node typing (NodeTyping);
//   - definite assignment (DefiniteAssignment);
//   - jump targets (JumpTargets);
//   - exception scopes (ExceptionScopes);
//   - the error code and coded throws (ErrorCodes, CodedHandlers);
//   - records (Records).
public static partial class IrVerifier
{
    public const int DefaultMaxErrors = 100;

    public static IrVerificationResult Verify(ExecutableProgram program, int maxErrors = DefaultMaxErrors)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxErrors, 1);
        var errors = new ErrorSink(maxErrors);
        new ProgramVerifier(program, errors).Run();
        return new IrVerificationResult(errors.Errors.ToImmutable());
    }

    // Verifies the program and raises an internal compiler error when it is refused
    // (CMP-IR-002(3)).
    public static void Require(ExecutableProgram program)
    {
        var result = Verify(program);
        if (!result.IsValid)
            throw new CompilerInvariantException("The IR verifier refused the program: " + string.Join("; ", result.Errors));
    }
}

public sealed record IrVerificationError(string Rule, string? Function, string Message)
{
    public override string ToString() => Function is null ? $"{Rule}: {Message}" : $"{Rule}: in '{Function}': {Message}";
}

public sealed record IrVerificationResult(ImmutableArray<IrVerificationError> Errors)
{
    public bool IsValid => Errors.IsEmpty;
}

// The rules the verifier checks, by their CMP-IR ids, and the clause each error cites.
public static class IrRules
{
    public const string NodeKinds = "CMP-IR-003";
    public const string ProgramStructure = "CMP-IR-004";
    public const string NodeTyping = "CMP-IR-005";
    public const string DefiniteAssignment = "CMP-IR-006";
    public const string JumpTargets = "CMP-IR-007";
    public const string ExceptionScopes = "CMP-IR-008";
    public const string ScalarKinds = "CMP-IR-018";
    public const string ArrayAllocation = "CMP-IR-019";
    public const string ErrorCodes = "CMP-IR-026";
    public const string CodedHandlers = "CMP-IR-027";
    public const string Records = "CMP-IR-028";
    public const string Witnesses = "CMP-IR-030";
    public const string Authority = "CMP-IR-035";
    public const string NominalInterfaces = "CMP-IR-032";
    public const string UnassignedFields = "CMP-IR-036";

    public static string Clause(string rule, int clause) => $"{rule}({clause})";
}

internal sealed class ErrorSink(int maxErrors)
{
    public ImmutableArray<IrVerificationError>.Builder Errors { get; } = ImmutableArray.CreateBuilder<IrVerificationError>();

    public bool Full => Errors.Count >= maxErrors;

    public void Add(string rule, int clause, string? function, string message)
    {
        if (!Full)
            Errors.Add(new IrVerificationError(IrRules.Clause(rule, clause), function, message));
    }
}
