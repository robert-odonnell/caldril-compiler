// Structural facts, read the same way from an RDPG parse and from the reference parser's
// tree. A fact is one line of text naming a relation between source spans: which operands
// an operator took, what a suffix was applied to, where a conditional's branches lie.
// Two parsers agree on a source when they state the same facts; the node kinds and tree
// shapes that carry the facts are free to differ.
//
//   B  binary operator (assignment included; the comma operator excluded)
//   P  prefix operator, `<T>x` included
//   S  suffix: call, member, index, nonnull, postfix (`++`/`--`), template, cast (`as`/`satisfies`), inst
//   C  conditional expression        I  if statement        A  arrow function body
//   ST statement extent (return, throw, break, continue, while, do, for)
//   TC conditional type   TU / TI  union / intersection members   TA  array or indexed access
//   TO type operator (keyof, readonly, unique)                    TF  function or constructor type result
//   TV `infer` variable and its constraint
//
// Spans are UTF-16 offsets, from the first token of a construct to the end of its last.

const span = s => (s ? s[0] + "-" + s[1] : "?");

// ---------------------------------------------------------------- reference side
// `nodes` is tsoracle's flat list: [kind, start, end, parent, operator?].
export function referenceFacts(nodes, source) {
  const kids = nodes.map(() => []);
  nodes.forEach((n, i) => { if (n[3] >= 0) kids[n[3]].push(i); });
  const sp = i => [nodes[i][1], nodes[i][2]];
  const facts = [];
  const suffix = (kind, i, operand) => facts.push(`S ${kind} ${span(sp(operand))} ${nodes[i][2]}`);
  nodes.forEach((n, i) => {
    const [kind, start, end] = n, c = kids[i];
    switch (kind) {
      case "BinaryExpression": {
        const op = c[1];
        if (nodes[op][0] === "CommaToken") break;
        facts.push(`B ${nodes[op][1]} ${source.slice(nodes[op][1], nodes[op][2])} ${span(sp(c[0]))} ${span(sp(c[2]))}`);
        break;
      }
      case "PrefixUnaryExpression": case "AwaitExpression": case "DeleteExpression": case "TypeOfExpression": case "VoidExpression": {
        // `-1` as a literal type is a literal, not an operation.
        if (nodes[n[3]][0] === "LiteralType") break;
        const operand = c[c.length - 1];
        facts.push(`P ${start} ${operatorText(source.slice(start, nodes[operand][1]))} ${span(sp(operand))}`);
        break;
      }
      case "TypeAssertionExpression": facts.push(`P ${start} <> ${span(sp(c[c.length - 1]))}`); break;
      case "PostfixUnaryExpression": suffix("postfix", i, c[0]); break;
      case "NonNullExpression": suffix("nonnull", i, c[0]); break;
      case "CallExpression": suffix("call", i, c[0]); break;
      case "PropertyAccessExpression": suffix("member", i, c[0]); break;
      case "ElementAccessExpression": suffix("index", i, c[0]); break;
      case "TaggedTemplateExpression": suffix("template", i, c[0]); break;
      case "AsExpression": case "SatisfiesExpression": suffix("cast", i, c[0]); break;
      case "ExpressionWithTypeArguments":
        // In a heritage clause this is how the reference parser spells a base; only elsewhere is it `f<T>`.
        if (nodes[n[3]][0] !== "HeritageClause") suffix("inst", i, c[0]);
        break;
      case "ConditionalExpression": facts.push(`C ${span(sp(c[0]))} ${span(sp(c[2]))} ${span(sp(c[4]))}`); break;
      case "IfStatement": facts.push(`I ${start} ${span(sp(c[0]))} ${span(sp(c[1]))} ${c[2] !== undefined ? span(sp(c[2])) : "-"}`); break;
      case "ArrowFunction": facts.push(`A ${start} ${span(sp(c[c.length - 1]))}`); break;
      case "ReturnStatement": case "ThrowStatement": case "BreakStatement": case "ContinueStatement": case "WhileStatement": case "DoStatement":
        facts.push(`ST ${kind.replace("Statement", "")} ${start} ${end}`); break;
      case "ForStatement": case "ForInStatement": case "ForOfStatement": facts.push(`ST For ${start} ${end}`); break;
      case "ConditionalType": facts.push(`TC ${span(sp(c[0]))} ${span(sp(c[1]))} ${span(sp(c[2]))} ${span(sp(c[3]))}`); break;
      case "UnionType": facts.push(`TU ${start} ${end} ${c.length}`); break;
      case "IntersectionType": facts.push(`TI ${start} ${end} ${c.length}`); break;
      case "ArrayType": case "IndexedAccessType": facts.push(`TA ${span(sp(c[0]))} ${end}`); break;
      case "TypeOperator": facts.push(`TO ${start} ${source.slice(start, nodes[c[0]][1]).trim()} ${span(sp(c[0]))}`); break;
      case "FunctionType": case "ConstructorType": facts.push(`TF ${start} ${span(sp(c[c.length - 1]))}`); break;
      case "InferType": { const p = kids[c[0]]; facts.push(`TV ${start} ${p.length > 1 ? span(sp(p[p.length - 1])) : "-"}`); break; }
    }
  });
  return facts;
}

// The operator at the start of `text`, without the comments and space between it and its operand.
function operatorText(text) {
  return text.replace(/\/\*[\s\S]*?\*\//g, "").replace(/\/\/[^\n\r]*/g, "").trim();
}

// ---------------------------------------------------------------- RDPG side
// `record` is one rdpg-inspector/v1 file record with its nodes (a full capture).
export function rdpgFacts(record) {
  const source = record.source, all = record.nodes, byId = new Map(all.map(n => [n.id, n]));
  const synthetic = n => n.category === "node" && n.kind.startsWith("__syn_");
  const kids = new Map();
  for (const n of all) {
    if (synthetic(n)) continue;
    let parent = n.parentId == null ? null : byId.get(n.parentId);
    while (parent && synthetic(parent)) parent = parent.parentId == null ? null : byId.get(parent.parentId);
    const key = parent ? parent.id : null;
    if (!kids.has(key)) kids.set(key, []);
    kids.get(key).push(n);
  }
  for (const list of kids.values()) list.sort((a, b) => a.start - b.start || a.end - b.end || Number(a.id) - Number(b.id));
  const childrenOf = n => (kids.get(n.id) ?? []).filter(c => c.category === "node" || c.category === "token");
  const spans = new Map();
  // The text a node covers: from its first token to its last.
  const sp = n => {
    if (n.category === "token") return [n.start, n.end];
    if (spans.has(n.id)) return spans.get(n.id);
    let lo = Infinity, hi = -Infinity;
    const stack = [n];
    while (stack.length) {
      const x = stack.pop();
      if (x.category === "token") { if (x.end > x.start) { lo = Math.min(lo, x.start); hi = Math.max(hi, x.end); } }
      else for (const c of kids.get(x.id) ?? []) if (c.category === "node" || c.category === "token") stack.push(c);
    }
    const result = lo === Infinity ? null : [lo, hi];
    spans.set(n.id, result);
    return result;
  };
  const text = n => source.slice(n.start, n.end);
  const nodesOf = n => childrenOf(n).filter(c => c.category === "node");
  const tokensOf = n => childrenOf(n).filter(c => c.category === "token");
  const base = kind => kind.replace(/^(Branch|ForIn)(?=[A-Z].*Suffix$)/, "");
  const pratt = new Set(["SingleExpression", "UnaryExpression", "LeftHandSideExpression", "DecoratorOperand", "BranchExpression", "ForInExpression"]);
  const facts = [];
  const suffix = (kind, operand, end) => facts.push(`S ${kind} ${span(operand)} ${end}`);
  // `?.` then one of: `[`, arguments, a name, a template.
  const chainKind = n => {
    const c = childrenOf(n.kind.endsWith("OptionalChainSuffix") && nodesOf(n)[0]?.kind === "OptionalChain" ? nodesOf(n)[0] : n);
    if (c.some(x => x.category === "token" && text(x) === "[")) return "index";
    if (c.some(x => x.category === "node" && (x.kind === "Arguments" || x.kind === "CallArguments"))) return "call";
    if (c.some(x => x.category === "node" && x.kind === "TemplateLiteral")) return "template";
    return "member";
  };
  for (const n of all) {
    if (n.category !== "node" || synthetic(n)) continue;
    const c = childrenOf(n);
    if (pratt.has(n.kind)) {
      if (c.length === 3 && c[0].category === "node" && c[1].category === "token" && c[2].category === "node")
        facts.push(`B ${c[1].start} ${text(c[1])} ${span(sp(c[0]))} ${span(sp(c[2]))}`);
      else if (c.length === 2 && c[0].category === "token" && c[1].category === "node")
        facts.push(`P ${c[0].start} ${text(c[0])} ${span(sp(c[1]))}`);
      else if (c.length === 2 && c[0].category === "node" && c[1].category === "node") {
        const operand = sp(c[0]), s = c[1], end = sp(n)[1];
        switch (base(s.kind)) {
          case "ConditionalSuffix": { const b = nodesOf(s); facts.push(`C ${span(operand)} ${span(sp(b[0]))} ${span(sp(b[1]))}`); break; }
          case "CastSuffix": suffix("cast", operand, end); break;
          case "PostIncrementSuffix": case "PostDecrementSuffix": suffix("postfix", operand, end); break;
          case "MemberIndexSuffix": suffix("index", operand, end); break;
          case "MemberDotSuffix": suffix("member", operand, end); break;
          case "CallSuffix": suffix("call", operand, end); break;
          case "TaggedTemplateSuffix": suffix("template", operand, end); break;
          case "NonNullSuffix": suffix("nonnull", operand, end); break;
          case "InstantiationSuffix": suffix("inst", operand, end); break;
          case "TypeArgumentsSuffix": suffix(nodesOf(s).some(x => x.kind === "TemplateLiteral") ? "template" : "call", operand, end); break;
          case "OptionalChainSuffix": suffix(chainKind(s), operand, end); break;
        }
      }
      continue;
    }
    switch (n.kind) {
      case "TypeAssertion": { const b = nodesOf(n); facts.push(`P ${n.start} <> ${span(sp(b[b.length - 1]))}`); break; }
      case "IfStatement": {
        const test = nodesOf(n).find(x => x.kind === "Expression"), body = nodesOf(n).filter(x => x.kind === "Statement");
        if (test && body[0]) facts.push(`I ${n.start} ${span(sp(test))} ${span(sp(body[0]))} ${body[1] ? span(sp(body[1])) : "-"}`);
        break;
      }
      case "ArrowFunction": case "BranchArrowFunction": case "ConditionalArrow": {
        const body = nodesOf(n).find(x => x.kind === "ArrowBody" || x.kind === "BranchArrowBody");
        if (body) facts.push(`A ${n.start} ${span(sp(body))}`);
        break;
      }
      case "ReturnStatement": case "ThrowStatement": case "BreakStatement": case "ContinueStatement":
        facts.push(`ST ${n.kind.replace("Statement", "")} ${n.start} ${sp(n)[1]}`); break;
      case "ThrowWithoutOperand": facts.push(`ST Throw ${n.start} ${sp(n)[1]}`); break;
      case "IterationStatement": {
        const first = c[0] && c[0].category === "token" ? text(c[0]) : "";
        facts.push(`ST ${first === "while" ? "While" : first === "do" ? "Do" : "For"} ${n.start} ${sp(n)[1]}`);
        break;
      }
      // The callee of `new` and a legacy-shaped decorator or base are chains the grammar spells out without the operator table.
      case "NewCallee": case "DecoratorExpression": case "ExtendsTarget": {
        let head = null, startAt = null, endAt = null;
        const walk = list => {
          for (const x of list) {
            if (x.category === "node" && (x.kind === "NamespaceName" || x.kind === "ExtendsContinuation")) { walk(childrenOf(x)); continue; }
            if (x.category === "node" && x.kind === "NewCalleeTypedTemplate") { suffix("template", [startAt, endAt], sp(x)[1]); endAt = sp(x)[1]; continue; }
            if (x.category === "node" && x.kind === "ExtendsAccess") {
              const inner = childrenOf(x);
              const kind = inner.some(t => t.category === "node" && t.kind === "Arguments") ? "call"
                : inner.some(t => t.category === "token" && text(t) === "[") ? "index"
                : inner.some(t => t.category === "node" && t.kind === "ExtendsAssertion") ? "nonnull"
                : inner.some(t => t.category === "node" && t.kind === "TemplateLiteral") ? "template" : "member";
              suffix(kind, [startAt, endAt], sp(x)[1]); endAt = sp(x)[1]; continue;
            }
            if (startAt === null) { const s = sp(x); if (!s) continue; if (x.category === "token" && text(x) === "(") head = "paren"; startAt = s[0]; endAt = s[1]; if (head !== "paren") continue; else { continue; } }
            if (head === "paren") { endAt = sp(x)[1]; if (x.category === "token" && text(x) === ")") head = null; continue; }
            if (x.category === "token" && text(x) === ".") { head = "dot"; continue; }
            if (x.category === "token" && text(x) === "#") continue;
            if (head === "dot") { suffix("member", [startAt, endAt], sp(x)[1]); endAt = sp(x)[1]; head = null; continue; }
            if (x.category === "node" && x.kind === "NewCalleeAccess") {
              const inner = childrenOf(x);
              const kind = inner.some(t => t.category === "token" && text(t) === "[") ? "index"
                : inner.some(t => t.category === "node" && t.kind === "NewCalleeAssertion") ? "nonnull"
                : inner.some(t => t.category === "node" && (t.kind === "NewCalleeTemplate" || t.kind === "NewCalleeTypedTemplate")) ? "template" : "member";
              suffix(kind, [startAt, endAt], sp(x)[1]); endAt = sp(x)[1]; continue;
            }
            if (x.category === "node" && x.kind === "Arguments") { suffix("call", [startAt, endAt], sp(x)[1]); endAt = sp(x)[1]; continue; }
            // Type arguments belong to the call or template that follows them, or to the heritage clause: not to the operand.
            if (x.category === "node" && x.kind === "TypeArguments") continue;
          }
        };
        walk(c);
        break;
      }
      case "ImportExpression": { const a = nodesOf(n).find(x => x.kind === "Arguments"); if (a) suffix("call", [c[0].start, c[0].end], sp(n)[1]); break; }
      case "Type": {
        const b = nodesOf(n), tail = b.find(x => x.kind === "ConditionalTypeTail");
        if (tail) { const t = nodesOf(tail); facts.push(`TC ${span(sp(b[0]))} ${span(sp(t[0]))} ${span(sp(t[1]))} ${span(sp(t[2]))}`); }
        break;
      }
      case "UnionType": case "UnconditionalUnionType": case "IntersectionType": case "UnconditionalIntersectionType":
        if (tokensOf(n).length) facts.push(`${n.kind.includes("Union") ? "TU" : "TI"} ${n.start} ${sp(n)[1]} ${nodesOf(n).length}`);
        break;
      case "PostfixType": {
        const b = nodesOf(n);
        for (let i = 1; i < b.length; i++) {
          if (b[i].kind === "TypeIndexSuffix") facts.push(`TA ${sp(b[0])[0]}-${sp(b[i - 1])[1]} ${sp(b[i])[1]}`);
        }
        break;
      }
      case "UniqueSymbolType": case "UnconditionalUniqueType":
      case "KeyOfType": case "ReadonlyType": case "UnconditionalKeyOfType": case "UnconditionalReadonlyType":
        facts.push(`TO ${n.start} ${text(c[0])} ${span(sp(c[1]))}`); break;
      case "InferType": case "ConstrainedInferType": {
        // `infer U extends C ? A : B` is read as one node; it is the conditional type that tests `infer U`.
        const b = nodesOf(n), constraint = b.find(x => x.kind === "UnconditionalType"), tail = b.find(x => x.kind === "InferConditionalTail");
        const name = b.find(x => x.kind === "Identifier");
        if (tail) { const t = nodesOf(tail); facts.push(`TC ${n.start}-${sp(name)[1]} ${span(sp(constraint))} ${span(sp(t[0]))} ${span(sp(t[1]))}`); }
        facts.push(`TV ${n.start} ${constraint && !tail ? span(sp(constraint)) : "-"}`);
        break;
      }
      case "FunctionType": case "ConstructorType": {
        // `abstract new () => T` is one type: it starts at `abstract`.
        const outer = n.parentId == null ? null : byId.get(n.parentId);
        const r = nodesOf(n).find(x => x.kind === "ReturnType");
        if (r) facts.push(`TF ${outer?.kind === "AbstractConstructorType" ? outer.start : n.start} ${span(sp(r))}`);
        break;
      }
    }
  }
  return facts;
}

// Compares two fact lists as multisets; returns counts per fact letter and the differences.
export function compareFacts(reference, rdpg) {
  const count = new Map();
  for (const f of reference) count.set(f, (count.get(f) ?? 0) + 1);
  const onlyRdpg = [];
  let matched = 0;
  for (const f of rdpg) { const k = count.get(f) ?? 0; if (k > 0) { count.set(f, k - 1); matched++; } else onlyRdpg.push(f); }
  const onlyReference = [];
  for (const [f, k] of count) for (let i = 0; i < k; i++) onlyReference.push(f);
  return { compared: reference.length, matched, onlyReference, onlyRdpg };
}
