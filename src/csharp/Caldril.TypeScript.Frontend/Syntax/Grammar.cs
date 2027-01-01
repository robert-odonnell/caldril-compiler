using Rdpg.Runtime;
using Caldril.Core;

namespace Caldril.TypeScript.Frontend.Syntax.Generated;

// rdpg completes these two classes from components/caldril-compiler/grammar/TypeScript.ebnf, the
// TypeScript grammar Phase 1 brought into agreement with the reference parser.
// This part owns their modifiers.
[RdpgParser]
internal sealed partial class TypeScriptParser
{
    // RDPG counts open rules and speculative guards. Probe the execution stack
    // as the generated parser enters either one, including inside lookahead.
    private new void Enter(NodeKind kind)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        base.Enter(kind);
    }

    // Speculative parsing consumes tokens without reporting them to the syntax sink.
    private new bool GuardExpect(ref int cursor, int limitCursor, TokenKind kind)
    {
        CompilationBudget.Checkpoint();
        return base.GuardExpect(ref cursor, limitCursor, kind);
    }

    private new int GuardAdvance(int cursor)
    {
        CompilationBudget.Checkpoint();
        return base.GuardAdvance(cursor);
    }

    private new GuardScope EnterGuard()
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return base.EnterGuard();
    }
}

[RdpgLexer]
internal sealed partial class TypeScriptLexer
{
}
