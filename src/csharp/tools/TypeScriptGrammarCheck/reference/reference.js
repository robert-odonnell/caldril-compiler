// Differential syntax checks against the pinned Microsoft TypeScript parser.
// A fact is a source-anchored relationship, not a raw AST-shape comparison.
export function compareTypeScript(ts, file) {
  if (typeof file.source !== "string")
    return { status: "no-source", findings: [], unclassified: [] };
  const source = file.source,
    mode = /\.(tsx|jsx)$/i.test(file.path)
      ? ts.ScriptKind.TSX
      : ts.ScriptKind.TS;
  const sf = ts.createSourceFile(
    file.path,
    source,
    ts.ScriptTarget.Latest,
    true,
    mode,
  );
  const diagnostics = sf.parseDiagnostics.map((d) => ({
    code: d.code,
    start: d.start ?? 0,
    end: (d.start ?? 0) + (d.length ?? 0),
    message: ts.flattenDiagnosticMessageText(d.messageText, " "),
  }));
  if (file.capture === "summary") {
    const findings = [];
    if (!diagnostics.length && file.parseStatus === "failed")
      findings.push({
        category: "acceptance-discrepancy",
        kind: "parser",
        start: file.diagnostics?.[0]?.start ?? 0,
        message:
          "TypeScript reports no syntax errors; rdpg reported a parse or lexical failure.",
      });
    if (diagnostics.length && file.parseStatus === "parsed")
      findings.push({
        category: "over-acceptance-candidate",
        kind: "parser",
        start: diagnostics[0].start,
        message: "rdpg accepted syntax rejected by the TypeScript reference.",
      });
    return {
      version: ts.version,
      mode: mode === ts.ScriptKind.TSX ? "TSX" : "TS",
      target: "Latest",
      status: diagnostics.length
        ? "reference-invalid"
        : file.parseStatus === "failed"
          ? "rdpg-failed"
          : "acceptance-agreement",
      diagnostics,
      nodes: [],
      findings,
      comparedFacts: 0,
      matchedFacts: 0,
      unclassified: [],
      coverage:
        "Acceptance only: summary capture has no tree for structural comparison.",
    };
  }
  const nodes = [],
    expected = [],
    actual = [],
    unclassified = new Map(),
    children = new Map();
  for (const n of file.nodes ?? []) {
    let list = children.get(n.parentId);
    if (!list) children.set(n.parentId, (list = []));
    list.push(n);
  }
  for (const list of children.values())
    list.sort((a, b) => a.start - b.start || Number(a.id) - Number(b.id));
  const bounds = (n) => [n.getStart(sf), n.end],
    rb = (n) => [n.start, n.end],
    raw = (n) => source.slice(n.start, n.end);
  const structural = new Set([
    "IfStatement",
    "ArrowFunction",
    "ReturnStatement",
    "ThrowStatement",
    "WhileStatement",
    "DoStatement",
    "BreakStatement",
    "ContinueStatement",
  ]);
  const canonical = (n) =>
    n.kind === ts.SyntaxKind.VariableStatement
      ? "VariableStatement"
      : ts.SyntaxKind[n.kind];
  function walk(n, parentId = null) {
    const id = String(nodes.length),
      kind = canonical(n),
      start = n === sf ? 0 : n.getStart(sf);
    nodes.push({ id, parentId, kind, start, end: n.end });
    let f = null;
    if (
      ts.isBinaryExpression(n) &&
      n.operatorToken.kind !== ts.SyntaxKind.CommaToken
    )
      f = {
        key: "binary:" + n.operatorToken.getStart(sf),
        kind: "binary",
        start,
        end: n.end,
        operator: n.operatorToken.getText(sf),
        left: bounds(n.left),
        right: bounds(n.right),
      };
    else if (ts.isPrefixUnaryExpression(n) && !ts.isLiteralTypeNode(n.parent))
      f = {
        key: "prefix:" + start,
        kind: "prefix",
        start,
        end: n.end,
        operator: ts.tokenToString(n.operator),
        operand: bounds(n.operand),
      };
    else if (
      ts.isAwaitExpression(n) ||
      ts.isDeleteExpression(n) ||
      ts.isTypeOfExpression(n) ||
      ts.isVoidExpression(n)
    )
      f = {
        key: "prefix:" + start,
        kind: "prefix",
        start,
        end: n.end,
        operator: source.slice(start, n.expression.getStart(sf)).trim(),
        operand: bounds(n.expression),
      };
    else if (ts.isIfStatement(n))
      f = {
        key: "if:" + start,
        kind: "if",
        start,
        end: n.end,
        test: bounds(n.expression),
        then: bounds(n.thenStatement),
        else: n.elseStatement ? bounds(n.elseStatement) : null,
      };
    else if (ts.isArrowFunction(n))
      f = {
        key: "arrow:" + start,
        kind: "arrow",
        start,
        end: n.end,
        body: bounds(n.body),
      };
    else if (structural.has(kind))
      f = { key: kind + ":" + start, kind, start, end: n.end };
    if (f) expected.push({ ...f, nodeId: id });
    else if (n.kind > ts.SyntaxKind.LastToken && n !== sf)
      unclassified.set(kind, (unclassified.get(kind) || 0) + 1);
    ts.forEachChild(n, (c) => {
      walk(c, id);
    });
  }
  walk(sf);
  for (const n of file.nodes ?? []) {
    if (n.category !== "node") continue;
    const c = children.get(n.id) || [],
      rule = c.filter((x) => x.category === "node");
    let f = null;
    if (n.kind === "SingleExpression") {
      const operators = c.filter((x) => x.category === "token");
      if (c.length === 3 && rule.length === 2 && operators.length === 1) {
        const op = operators[0];
        f = {
          key: "binary:" + op.start,
          kind: "binary",
          start: n.start,
          end: n.end,
          operator: raw(op),
          left: rb(c[0]),
          right: rb(c[2]),
        };
      } else if (
        c.length === 2 &&
        c[0].category === "token" &&
        c[1].category === "node"
      )
        f = {
          key: "prefix:" + n.start,
          kind: "prefix",
          start: n.start,
          end: n.end,
          operator: raw(c[0]),
          operand: rb(c[1]),
        };
    } else if (n.kind === "IfStatement") {
      const test = rule.find((x) => x.kind === "Expression"),
        statements = rule.filter((x) => x.kind === "Statement");
      if (test && statements[0])
        f = {
          key: "if:" + n.start,
          kind: "if",
          start: n.start,
          end: n.end,
          test: rb(test),
          then: rb(statements[0]),
          else: statements[1] ? rb(statements[1]) : null,
        };
    } else if (n.kind === "ArrowFunction") {
      const body = rule.find((x) => x.kind === "ArrowBody");
      if (body)
        f = {
          key: "arrow:" + n.start,
          kind: "arrow",
          start: n.start,
          end: n.end,
          body: rb(body),
        };
    } else if (
      n.kind === "IterationStatement" &&
      c[0]?.category === "token" &&
      ["while", "do"].includes(raw(c[0]))
    ) {
      const kind = raw(c[0]) === "while" ? "WhileStatement" : "DoStatement";
      f = { key: kind + ":" + n.start, kind, start: n.start, end: n.end };
    } else if (structural.has(n.kind))
      f = {
        key: n.kind + ":" + n.start,
        kind: n.kind,
        start: n.start,
        end: n.end,
      };
    if (f) actual.push({ ...f, nodeId: n.id });
  }
  const findings = [];
  let matched = 0;
  const amap = new Map(actual.map((x) => [x.key, x]));
  const comparable = (f) => {
    const { nodeId, key, ...rest } = f;
    return JSON.stringify(rest);
  };
  if (!diagnostics.length && file.parseStatus === "parsed") {
    for (const e of expected) {
      const a = amap.get(e.key);
      if (a) amap.delete(e.key);
      if (a && comparable(e) === comparable(a)) {
        matched++;
        continue;
      }
      findings.push({
        category: "structural-discrepancy",
        kind: e.kind,
        start: e.start,
        end: e.end,
        nodeId: a?.nodeId,
        referenceNodeId: e.nodeId,
        message: a
          ? "Different " + e.kind + " grouping or attachment"
          : "No corresponding " + e.kind + " structure in the rdpg tree",
        expected: e,
        actual: a ?? null,
      });
    }
    for (const a of amap.values())
      findings.push({
        category: "structural-discrepancy",
        kind: a.kind,
        start: a.start,
        end: a.end,
        nodeId: a.nodeId,
        message:
          "rdpg produced a " + a.kind + " structure absent from the reference",
        expected: null,
        actual: a,
      });
  } else if (!diagnostics.length && file.parseStatus === "failed")
    findings.push({
      category: "acceptance-discrepancy",
      kind: "parser",
      start: file.diagnostics?.[0]?.start ?? 0,
      message:
        "TypeScript reports no syntax errors; rdpg reported a parse or lexical failure.",
    });
  else if (diagnostics.length && file.parseStatus === "parsed")
    findings.push({
      category: "over-acceptance-candidate",
      kind: "parser",
      start: diagnostics[0].start,
      message:
        "rdpg accepted syntax rejected by the TypeScript reference. This input is outside the valid corpus.",
    });
  return {
    version: ts.version,
    mode: mode === ts.ScriptKind.TSX ? "TSX" : "TS",
    target: "Latest",
    status: diagnostics.length
      ? "reference-invalid"
      : file.parseStatus !== "parsed"
        ? "rdpg-failed"
        : findings.length
          ? "discrepancy"
          : "partial-agreement",
    diagnostics,
    nodes,
    findings,
    matchedFacts: matched,
    comparedFacts: expected.length,
    unclassified: [...unclassified].map(([kind, count]) => ({ kind, count })),
    scope:
      "Binary and prefix grouping, if/else attachment, arrow bodies, and selected statement boundaries. Other structures are unclassified. Syntactic diagnostics only; binding, typechecking, and runtime equivalence are not checked.",
  };
}
