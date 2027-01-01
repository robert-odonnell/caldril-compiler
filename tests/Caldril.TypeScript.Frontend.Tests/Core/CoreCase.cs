using System.Text;

namespace Caldril.TypeScript.Frontend.Tests.Core;

internal enum CoreOutcome
{
    Prints,
    Compiles,
    Refused,
    Traps,
}

// One program for one intent: what one rule of the profile or the specification accepts, refuses, prints or traps on.
// `Expected` holds the lines printed, or parts of the diagnostics or of the trap. A part of a diagnostic is a rule's
// id, TypeScript's code, or words of the message.
internal sealed record CoreCase(string Area, int Line, string Rule, string Intent, CoreOutcome Outcome, IReadOnlyList<string> Expected,
    IReadOnlyList<(string Path, string Text)> Files, bool Alone, TestLevel? Level = null)
{
    internal bool MultiModule => Files.Any(static file => file.Path.Contains('/'));
    internal const string Main = "";

    // Whether it waits: its lines then stand in an async function that the program awaits.
    internal bool Waits => Outcome == CoreOutcome.Prints && Files[0].Text.Contains("await ", StringComparison.Ordinal);

    internal string Name => Rule.Length == 0 ? Intent : $"{Rule}: {Intent}";

    // An area is a file of cases:
    //
    //     //# intent
    //     // spec: the rule
    //     source
    //     //= a line it prints
    //
    // `//! part` stands for a refusal, one line for each diagnostic, and `//^ part` for a trap. `//@ name.ts` starts another file of the case, which
    // the case imports as "./name.ts", and `//@ Library/name.ts` one of a library it refers to. `//# alone intent`
    // keeps the case out of the shared programs, as do `//# level 2`, `//# level 3` and `//# level 4`.
    // `//! = message` expects an exact uncoded error.
    // `//# compile` checks the linked image without a host. Each optional
    // `//! import library Interface.method` checks a native requirement.
    // `//! note: text` matches advice attached to a multi-module diagnostic.
    // Use `alone` for a case
    // whose output comes after its last line, whose files have effects, that waits outside a function, or that is refused
    // with an error in no file of its own.
    internal static IEnumerable<CoreCase> Read(string area, string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var at = Array.FindIndex(lines, static line => line.StartsWith("//# ", StringComparison.Ordinal)); at >= 0 && at < lines.Length;)
        {
            var start = at;
            var head = lines[at++][4..].Trim();
            // CMP-HIL-001. A numbered case runs alone at the named level.
            TestLevel? level = head.StartsWith("level 4 ", StringComparison.Ordinal) ? TestLevel.Level4
                : head.StartsWith("level 3 ", StringComparison.Ordinal) ? TestLevel.Level3
                : head.StartsWith("level 2 ", StringComparison.Ordinal) ? TestLevel.Level2 : null;
            if (level.HasValue)
                head = head[8..];
            var compile = head.StartsWith("compile ", StringComparison.Ordinal);
            var alone = compile || head.StartsWith("alone ", StringComparison.Ordinal);
            if (compile)
                head = head[8..];
            else if (alone)
                head = head[6..];
            var rule = at < lines.Length && lines[at].StartsWith("// spec: ", StringComparison.Ordinal) ? lines[at++][9..].Trim() : "";
            var files = new List<(string Path, StringBuilder Text)> { (Main, new()) };
            var expected = new List<string>();
            CoreOutcome? outcome = compile ? CoreOutcome.Compiles : null;
            for (; at < lines.Length && !lines[at].StartsWith("//# ", StringComparison.Ordinal); at++)
            {
                var line = lines[at];
                if (line.StartsWith("//@ ", StringComparison.Ordinal))
                    files.Add((line[4..].Trim(), new()));
                else if (compile && line.StartsWith("//! import ", StringComparison.Ordinal))
                    expected.Add(line[11..]);
                else if (line.StartsWith("//=", StringComparison.Ordinal) || line.StartsWith("//! ", StringComparison.Ordinal) || line.StartsWith("//^ ", StringComparison.Ordinal))
                {
                    var kind = line[2] switch { '=' => CoreOutcome.Prints, '!' => CoreOutcome.Refused, _ => CoreOutcome.Traps };
                    if (outcome is { } earlier && earlier != kind)
                        throw new FormatException($"{area}:{at + 1}: a case has one kind of outcome.");
                    outcome = kind;
                    expected.Add(line.Length > 4 ? line[4..] : "");
                }
                else
                    files[^1].Text.Append(line).Append('\n');
            }
            yield return new(area, start + 1, rule, head, outcome ?? CoreOutcome.Prints, expected,
                [.. files.Select(static file => (file.Path, file.Text.ToString()))], alone || level.HasValue || files.Any(static f => f.Path.Contains('/')),
                level);
        }
    }
}
