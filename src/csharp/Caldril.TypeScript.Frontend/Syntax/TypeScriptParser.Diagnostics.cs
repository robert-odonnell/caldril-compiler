#if TSPARSE
namespace TsParse.Generated;
#else
namespace Caldril.TypeScript.Frontend.Syntax.Generated;
#endif

partial class TypeScriptParser
{
    // Each syntax sink finds the callee among its own unfinished productions.
    // TS1209 quotes the original callee, excluding its type arguments.
    internal static string RejectionMessage(int code, string message, string text, Func<SyntaxNode?> newCallee)
    {
        if (code != 1209)
            return message;
        var callee = newCallee();
        var name = callee is null ? "" : text[callee.Span.Start..callee.Span.End];
        return message.Replace("{0}", name, StringComparison.Ordinal);
    }
}
