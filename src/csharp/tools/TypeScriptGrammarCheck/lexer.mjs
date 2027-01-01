import { fileURLToPath } from "node:url";

// The inspector compiles this file. Use the project source even when a
// comparison reads a candidate grammar or an external corpus.
export const typeScriptLexer = ["--lexer-partial", fileURLToPath(
  new URL("../../Caldril.TypeScript.Frontend/Syntax/TypeScriptLexer.TokenRules.cs", import.meta.url),
)];
