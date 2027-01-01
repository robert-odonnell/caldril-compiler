// The grammar, run through the engine the editor itself uses.
//
// A TextMate grammar is only as good as what it actually produces, so these
// tests tokenize a real manifest and ask what scope a given piece of text landed in,
// rather than asserting anything about the grammar file's shape.

import assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';
import test from 'node:test';

import * as oniguruma from 'vscode-oniguruma';
import * as textmate from 'vscode-textmate';

const root = path.resolve(__dirname, '..', '..');

let registry: textmate.Registry | undefined;

async function grammarFor(scopeName: string): Promise<textmate.IGrammar> {
  if (!registry) {
    const wasm = fs.readFileSync(
      path.join(root, 'node_modules', 'vscode-oniguruma', 'release', 'onig.wasm'),
    );
    await oniguruma.loadWASM(wasm.buffer as ArrayBuffer);
    registry = new textmate.Registry({
      onigLib: Promise.resolve({
        createOnigScanner: (sources) => new oniguruma.OnigScanner(sources),
        createOnigString: (value) => new oniguruma.OnigString(value),
      }),
      loadGrammar: async (scope) => {
        const file =
          scope === 'source.caldril-project' ? 'caldril-project.tmLanguage.json' : undefined;
        if (!file) {
          return null;
        }
        const text = fs.readFileSync(path.join(root, 'syntaxes', file), 'utf8');
        return textmate.parseRawGrammar(text, file);
      },
    });
  }
  const grammar = await registry.loadGrammar(scopeName);
  assert.ok(grammar, `the ${scopeName} grammar failed to load`);
  return grammar;
}

interface Token {
  readonly text: string;
  readonly scopes: readonly string[];
}

async function tokenize(source: string, scopeName: string): Promise<Token[]> {
  const grammar = await grammarFor(scopeName);
  const tokens: Token[] = [];
  let state = textmate.INITIAL;
  for (const line of source.split('\n')) {
    const result = grammar.tokenizeLine(line, state);
    for (const token of result.tokens) {
      const text = line.substring(token.startIndex, token.endIndex);
      if (text.trim().length > 0) {
        tokens.push({ text, scopes: token.scopes });
      }
    }
    state = result.ruleStack;
  }
  return tokens;
}

/**
 * The scopes of the first token that covers `text`.
 *
 * A token carries the whitespace the grammar handed it — a whole comment
 * body rather than its words — so the match is on
 * the trimmed token first, and on a token that contains the text second.
 */
function scopesOf(tokens: readonly Token[], text: string): readonly string[] {
  const found =
    tokens.find((token) => token.text.trim() === text) ??
    tokens.find((token) => token.text.includes(text));
  assert.ok(found, `no token covered '${text}'`);
  return found.scopes;
}

function assertScope(
  tokens: readonly Token[],
  text: string,
  expected: string,
): void {
  const scopes = scopesOf(tokens, text);
  assert.ok(
    scopes.some((scope) => scope.startsWith(expected)),
    `'${text}' was scoped ${scopes.join(', ')}, which does not include ${expected}`,
  );
}

test('a project manifest highlights its keys, paths and comments', async () => {
  const tokens = await tokenize(
    ['# the demo', 'module: Demo', 'language: typescript', 'main: b.ts', 'files:', '  a.ts', 'references:', '  Shared.rhil'].join(
      '\n',
    ),
    'source.caldril-project',
  );
  assertScope(tokens, 'module', 'keyword.other.key');
  assertScope(tokens, 'Demo', 'entity.name.namespace');
  assertScope(tokens, 'language', 'keyword.other.key');
  assertScope(tokens, 'main', 'keyword.other.key');
  assertScope(tokens, 'files', 'keyword.other.section');
  assertScope(tokens, 'a.ts', 'string.unquoted.path');
  assertScope(tokens, 'the', 'comment.line');
});
