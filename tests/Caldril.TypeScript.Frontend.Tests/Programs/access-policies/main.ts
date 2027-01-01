import { PolicyEngine } from "./engine.ts";
import { ACTIONS, explain, principalName, subjectName } from "./model.ts";
import type { Action, Grant, Principal } from "./model.ts";

const ana: Principal = { kind: "user", id: "ana", groups: ["finance", "staff"], suspended: false };
const bo: Principal = { kind: "user", id: "bo", groups: ["staff"], suspended: false };
const cleo: Principal = { kind: "user", id: "cleo", groups: ["finance"], suspended: true };
const dee: Principal = { kind: "user", id: "dee", groups: [], suspended: false };
const indexer: Principal = { kind: "service", id: "indexer", scopes: ["read"] };
const backup: Principal = { kind: "service", id: "backup", scopes: ["read", "delete"] };
const anonymous: Principal = { kind: "anonymous" };
const everyone: readonly Principal[] = [ana, bo, cleo, dee, indexer, backup, anonymous];

const engine = new PolicyEngine()
  .addResource({ kind: "folder", id: "root", parent: null })
  .addResource({ kind: "folder", id: "finance", parent: "root" })
  .addResource({ kind: "folder", id: "public", parent: "root" })
  .addResource({ kind: "document", id: "budget", parent: "finance", confidential: false, lockedBy: null })
  .addResource({ kind: "document", id: "salaries", parent: "finance", confidential: true, lockedBy: null })
  .addResource({ kind: "document", id: "handbook", parent: "public", confidential: false, lockedBy: "bo" });

const grants: Grant[] = [
  { effect: "allow", subject: { kind: "group", name: "staff" }, resource: "root", role: "viewer" },
  { effect: "allow", subject: { kind: "group", name: "finance" }, resource: "finance", role: "editor" },
  { effect: "allow", subject: { kind: "user", id: "ana" }, resource: "salaries", role: "owner" },
  { effect: "allow", subject: { kind: "everyone" }, resource: "public", role: "viewer" },
  { effect: "allow", subject: { kind: "user", id: "bo" }, resource: "handbook", role: "editor" },
  { effect: "allow", subject: { kind: "user", id: "dee" }, resource: "handbook", role: "editor" },
  { effect: "allow", subject: { kind: "service", id: "indexer" }, resource: "root", role: "editor" },
  { effect: "allow", subject: { kind: "service", id: "backup" }, resource: "root", role: "owner" },
  { effect: "deny", subject: { kind: "user", id: "bo" }, resource: "finance", actions: ["read", "comment"] },
  { effect: "deny", subject: { kind: "service", id: "backup" }, resource: "salaries", actions: ["delete"] },
];
for (const grant of grants) {
  engine.grant(grant);
}
console.log(
  "grants: " + String(grants.filter((g) => g.effect === "allow").length) + " allow, " +
    String(grants.filter((g) => g.effect === "deny").length) + " deny; first is for " + subjectName(grants[0].subject),
);

function ask(principal: Principal, action: Action, resource: string): void {
  const decision = engine.check(principal, action, resource);
  const question = principalName(principal).padEnd(12) + (action + " " + resource).padEnd(20);
  if (decision.allowed) {
    console.log(question + "yes, as " + decision.role + " via " + decision.via);
  } else {
    console.log(question + "no: " + explain(decision.reason));
  }
}

console.log("-- decisions");
ask(ana, "edit", "budget");
ask(ana, "delete", "budget");
ask(ana, "administer", "salaries");
ask(bo, "read", "budget");
ask(bo, "read", "handbook");
ask(bo, "edit", "handbook");
ask(dee, "edit", "handbook");
ask(dee, "comment", "handbook");
ask(dee, "read", "budget");
ask(cleo, "read", "budget");
ask(indexer, "read", "budget");
ask(indexer, "read", "salaries");
ask(indexer, "edit", "budget");
ask(backup, "delete", "budget");
ask(backup, "delete", "salaries");
ask(backup, "read", "salaries");
ask(anonymous, "read", "handbook");
ask(anonymous, "read", "budget");
ask(anonymous, "comment", "handbook");
ask(ana, "read", "archive");

console.log("-- effective permissions");
for (const principal of [ana, bo, dee, backup]) {
  const perDocument = ["budget", "salaries", "handbook"].map((doc) => {
    const actions = engine.allowedActions(principal, doc, ACTIONS);
    return doc + "=" + (actions.length === 0 ? "-" : actions.map((a) => a.charAt(0)).join(""));
  });
  console.log(principalName(principal).padEnd(12) + perDocument.join("  "));
}

console.log("-- who can");
for (const [action, resource] of [["read", "handbook"], ["edit", "budget"], ["read", "salaries"], ["delete", "handbook"]] as const) {
  const names = engine.whoCan(action, resource, everyone).map(principalName);
  console.log(action + " " + resource + ": " + (names.length === 0 ? "(nobody)" : names.join(", ")));
}

console.log("-- changes");
console.log("revoked from bo on finance: " + String(engine.revoke("finance", { kind: "user", id: "bo" })));
ask(bo, "read", "budget");
console.log("revoked from finance group: " + String(engine.revoke("finance", { kind: "group", name: "finance" })));
ask(ana, "edit", "budget");
ask(ana, "edit", "salaries");
console.log("revoked from nobody: " + String(engine.revoke("budget", { kind: "user", id: "zed" })));
for (const attempt of [
  () => engine.addResource({ kind: "folder", id: "root", parent: null }),
  () => engine.addResource({ kind: "document", id: "memo", parent: "drafts", confidential: false, lockedBy: null }),
  () => engine.grant({ effect: "allow", subject: { kind: "everyone" }, resource: "memo", role: "viewer" }),
]) {
  try {
    attempt();
    console.log("accepted");
  } catch (error) {
    console.log("refused: " + (error instanceof Error ? error.message : "?"));
  }
}

const allowed = engine.audit.filter((entry) => entry.allowed).length;
console.log("audit: " + String(engine.audit.length) + " checks, " + String(allowed) + " allowed");
const byPrincipal = new Map<string, number>();
for (const entry of engine.audit) {
  if (!entry.allowed) {
    byPrincipal.set(entry.principal, (byPrincipal.get(entry.principal) ?? 0) + 1);
  }
}
console.log("denials: " + Array.from(byPrincipal).map(([name, count]) => name + " " + String(count)).join(", "));
