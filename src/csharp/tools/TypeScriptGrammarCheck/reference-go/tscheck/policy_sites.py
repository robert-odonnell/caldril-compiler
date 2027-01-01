#!/usr/bin/env python3
"""Find policy-sensitive AST sites even when the compiler stopped before the profile pass.

Each JSON line supplies hash and files [{path, text}]. Preserve the caller's
project key and source order. Spans are half-open UTF-16 offsets after a BOM.
A site shows syntactic incidence only, including in recovered syntax trees.
"""
import argparse
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

from collect import PIN, encode


# Parse supplied texts in memory. The Go overlay exposes the pin's internal
# parser without editing the checkout, consulting any reported diagnostics or
# loading the project's imports from the host.
FIND_SITES = r'''package main

import (
    "encoding/json"
    "io"
    "os"
    "strings"

    "github.com/microsoft/TypeScript/tsc/internal/ast"
    "github.com/microsoft/TypeScript/tsc/internal/core"
    "github.com/microsoft/TypeScript/tsc/internal/parser"
    "github.com/microsoft/TypeScript/tsc/internal/scanner"
    "github.com/microsoft/TypeScript/tsc/internal/tspath"
)

type source struct {
    Path string
    Text *string
}

type project struct {
    Hash string
    Files []source
}

type result struct {
    Hash string `json:"hash"`
    Sites [][4]any `json:"sites"`
}

func rule(n *ast.Node) string {
    switch n.Kind {
    case ast.KindImportType:
        return "import-type"
    case ast.KindVoidExpression:
        return "void-operator"
    case ast.KindBinaryExpression:
        expr := n.AsBinaryExpression()
        op := expr.OperatorToken.Kind
        if op != ast.KindEqualsEqualsToken && op != ast.KindExclamationEqualsToken {
            return ""
        }
        // Parentheses preserve the literal. Assertions and identifiers
        // (including undefined) are not literal null operands.
        if ast.SkipParentheses(expr.Left).Kind == ast.KindNullKeyword ||
            ast.SkipParentheses(expr.Right).Kind == ast.KindNullKeyword {
            if op == ast.KindEqualsEqualsToken { return "null-equality" }
            return "null-inequality"
        }
    }
    return ""
}

func (r *result) inspect(src source) {
    if src.Path == "" || src.Text == nil { panic("expected source path and text for " + r.Hash) }
    name := tspath.ToRootedFilePath(src.Path, tspath.RootedDirectoryPathFromNormalized("/"))
    opts := ast.SourceFileParseOptions{
        FileName: name, PathKey: tspath.PathKey(name.AsString()),
        ExternalModuleIndicatorOptions: ast.ExternalModuleIndicatorOptions{Force: !name.IsDeclarationFile()},
    }
    file := parser.ParseSourceFile(opts, strings.TrimPrefix(*src.Text, "\uFEFF"), core.EnsureScriptKindFromFileName(name))
    var visit ast.Visitor
    visit = func(n *ast.Node) bool {
        if label := rule(n); label != "" {
            pos := file.GetPositionMap()
            start := min(scanner.SkipTrivia(file.Text(), n.Pos()), n.End())
            r.Sites = append(r.Sites, [4]any{label, src.Path, pos.UTF8ToUTF16(start), pos.UTF8ToUTF16(n.End())})
        }
        return n.ForEachChild(visit)
    }
    visit(file.AsNode())
}

func main() {
    input := json.NewDecoder(os.Stdin)
    output := json.NewEncoder(os.Stdout)
    seen := map[string]bool{}
    for {
        var p project
        err := input.Decode(&p)
        if err == io.EOF { break }
        if err != nil { panic(err) }
        if p.Hash == "" || seen[p.Hash] || p.Files == nil { panic("missing or duplicate project key or missing sources: " + p.Hash) }
        seen[p.Hash] = true
        r := result{Hash:p.Hash, Sites:[][4]any{}}
        for _, f := range p.Files { r.inspect(f) }
        if err := output.Encode(r); err != nil { panic(err) }
    }
}
'''


def scan(upstream, source, out):
    if source.resolve() == out.resolve():
        raise ValueError('Input and output must differ')
    if subprocess.check_output(['git', '-C', upstream, 'rev-parse', 'HEAD']).decode().strip() != PIN:
        raise ValueError(f'Expected upstream {PIN}')
    root = upstream.resolve() / 'tsc'
    out.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=out.parent) as tmp:
        directory = Path(tmp).resolve()
        helper = directory / 'main.go'
        helper.write_text(FIND_SITES)
        overlay = directory / 'overlay.json'
        overlay.write_bytes(encode({'Replace': {str(root / 'internal/rillpolicysites/main.go'): str(helper)}}))
        result = directory / 'sites.jsonl'
        with source.open('rb') as inputs, result.open('wb') as outputs:
            subprocess.run(['go', 'run', '-overlay', overlay, './internal/rillpolicysites'],
                           cwd=root, stdin=inputs, stdout=outputs, check=True)
        result.replace(out)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--upstream', type=Path, required=True)
    parser.add_argument('--input', type=Path, required=True)
    parser.add_argument('--out', type=Path, required=True)
    args = parser.parse_args()
    scan(args.upstream, args.input, args.out)
