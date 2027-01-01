// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/relater.go:
// inferFromLiteralPartsToTemplateLiteral; checker.go: parseBigIntLiteralType.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. String literal and template literal sources share this
// matcher. Strings are UTF-16 here, so
// a placeholder with no delimiter consumes one code point (a surrogate pair is kept whole), which
// is what upstream's DecodeJSStringRune does over its UTF-8 representation, so
// CombineSurrogatePairs has nothing to do.

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // This function infers from the text parts and type parts of a source literal to a target template literal. The number
    // of text parts is always one more than the number of type parts, and a source string literal is treated as a source
    // with one text part and zero type parts. The function returns an array of inferred string or template literal types
    // corresponding to the placeholders in the target template literal, or null if the source doesn't match the target.
    //
    // We first check that the starting source text part matches the starting target text part, and that the ending source
    // text part matches the ending target text part. We then iterate through the remaining target text parts, finding
    // a match for each in the source and inferring string or template literal types created from the segments of the source
    // that occur between the matches. During this iteration, seg holds the index of the current text part in the sourceTexts
    // array and pos holds the current character position in the current text part.
    //
    // Consider inference from type `<<${string}>.<${number}-${number}>>` to type `<${string}.${string}>`, i.e.
    //
    //	sourceTexts = ['<<', '>.<', '-', '>>']
    //	sourceTypes = [string, number, number]
    //	target.texts = ['<', '.', '>']
    //
    // We first match '<' in the target to the start of '<<' in the source and '>' in the target to the end of '>>' in
    // the source. The first match for the '.' in target occurs at character 1 in the source text part at index 1, and thus
    // the first inference is the template literal type `<${string}>`. The remainder of the source makes up the second
    // inference, the template literal type `<${number}-${number}>`.
    private List<Type>? InferFromLiteralPartsToTemplateLiteral(List<string> sourceTexts, IReadOnlyList<Type> sourceTypes, TemplateLiteralType target)
    {
        var lastSourceIndex = sourceTexts.Count - 1;
        var sourceStartText = sourceTexts[0];
        var sourceEndText = sourceTexts[lastSourceIndex];
        var targetTexts = target.Texts;
        var lastTargetIndex = targetTexts.Count - 1;
        var targetStartText = targetTexts[0];
        var targetEndText = targetTexts[lastTargetIndex];
        if (lastSourceIndex == 0 && sourceStartText.Length < targetStartText.Length + targetEndText.Length ||
            !sourceStartText.StartsWith(targetStartText, StringComparison.Ordinal) || !sourceEndText.EndsWith(targetEndText, StringComparison.Ordinal))
            return null;
        var remainingEndText = sourceEndText[..^targetEndText.Length];
        var seg = 0;
        var pos = targetStartText.Length;
        var matches = new List<Type>();
        string GetSourceText(int index) => index < lastSourceIndex ? sourceTexts[index] : remainingEndText;
        void AddMatch(int s, int p)
        {
            Type matchType;
            if (s == seg)
            {
                matchType = GetStringLiteralType(GetSourceText(s)[pos..p]);
            }
            else
            {
                var matchTexts = new List<string>(s - seg + 1) { sourceTexts[seg][pos..] };
                for (var k = seg + 1; k < s; k++)
                    matchTexts.Add(sourceTexts[k]);
                matchTexts.Add(GetSourceText(s)[..p]);
                matchType = GetTemplateLiteralType(matchTexts, [.. sourceTypes.Skip(seg).Take(s - seg)]);
            }
            matches.Add(matchType);
            seg = s;
            pos = p;
        }
        for (var i = 1; i < lastTargetIndex; i++)
        {
            var delim = targetTexts[i];
            if (delim.Length > 0)
            {
                var s = seg;
                var p = pos;
                while (true)
                {
                    var d = GetSourceText(s).IndexOf(delim, p, StringComparison.Ordinal);
                    if (d >= 0)
                    {
                        p = d;
                        break;
                    }
                    s++;
                    if (s == sourceTexts.Count)
                        return null;
                    p = 0;
                }
                AddMatch(s, p);
                pos += delim.Length;
            }
            else if (GetSourceText(seg) is var sourceText && pos < sourceText.Length)
            {
                // Consume one code point at a time, matching the string iterator
                // (`[x, ..._] = s`) rather than UTF-16 code-unit indexing (`s[0]`).
                var size = char.IsHighSurrogate(sourceText[pos]) && pos + 1 < sourceText.Length && char.IsLowSurrogate(sourceText[pos + 1]) ? 2 : 1;
                AddMatch(seg, pos + size);
            }
            else if (seg < lastSourceIndex)
            {
                AddMatch(seg + 1, 0);
            }
            else
            {
                return null;
            }
        }
        AddMatch(lastSourceIndex, GetSourceText(lastSourceIndex).Length);
        return matches;
    }

    // Inference validates the captured text with IsValidBigIntString first.
    // Use the same sign, radix and zero normalization as a bigint expression.
    internal Type ParseBigIntLiteralType(string text) =>
        GetBigIntLiteralType(JsNumber.ParsePseudoBigInt(text, negative: false));
}
