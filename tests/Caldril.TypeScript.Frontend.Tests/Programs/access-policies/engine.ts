import { ROLE_ACTIONS } from "./model.ts";
import type { Action, Decision, Grant, Principal, Resource, Role, Subject } from "./model.ts";

const ROLE_RANK: Record<Role, number> = { viewer: 1, commenter: 2, editor: 3, owner: 4 };

function matches(subject: Subject, principal: Principal): boolean {
  switch (subject.kind) {
    case "everyone":
      return true;
    case "user":
      return principal.kind === "user" && principal.id === subject.id;
    case "group":
      return principal.kind === "user" && principal.groups.includes(subject.name);
    case "service":
      return principal.kind === "service" && principal.id === subject.id;
  }
}

export interface AuditEntry {
  readonly principal: string;
  readonly action: Action;
  readonly resource: string;
  readonly allowed: boolean;
}

export class PolicyEngine {
  private readonly resources = new Map<string, Resource>();
  private readonly grants: Grant[] = [];
  readonly audit: AuditEntry[] = [];

  addResource(resource: Resource): this {
    if (this.resources.has(resource.id)) {
      throw new Error("resource " + resource.id + " already exists");
    }
    if (resource.parent !== null && !this.resources.has(resource.parent)) {
      throw new Error(resource.id + " refers to the missing folder " + resource.parent);
    }
    this.resources.set(resource.id, resource);
    return this;
  }

  grant(grant: Grant): this {
    if (!this.resources.has(grant.resource)) {
      throw new Error("cannot grant on the missing resource " + grant.resource);
    }
    this.grants.push(grant);
    return this;
  }

  revoke(resource: string, subject: Subject): number {
    let removed = 0;
    for (let i = this.grants.length - 1; i >= 0; i--) {
      const grant = this.grants.at(i);
      if (grant === undefined) throw new Error("missing grant");
      if (grant.resource !== resource || grant.subject.kind !== subject.kind) {
        continue;
      }
      const same =
        (grant.subject.kind === "user" && subject.kind === "user" && grant.subject.id === subject.id) ||
        (grant.subject.kind === "group" && subject.kind === "group" && grant.subject.name === subject.name) ||
        (grant.subject.kind === "service" && subject.kind === "service" && grant.subject.id === subject.id) ||
        grant.subject.kind === "everyone";
      if (same) {
        this.grants.splice(i, 1);
        removed++;
      }
    }
    return removed;
  }

  // The resource and its ancestors, nearest first.
  private lineage(id: string): Resource[] {
    const chain: Resource[] = [];
    let cursor: string | null = id;
    while (cursor !== null) {
      const resource = this.resources.get(cursor);
      if (resource === undefined) {
        break;
      }
      chain.push(resource);
      cursor = resource.parent;
    }
    return chain;
  }

  check(principal: Principal, action: Action, resourceId: string): Decision {
    const decision = this.decide(principal, action, resourceId);
    this.audit.push({
      principal: principal.kind === "anonymous" ? "anonymous" : principal.id,
      action,
      resource: resourceId,
      allowed: decision.allowed,
    });
    return decision;
  }

  private decide(principal: Principal, action: Action, resourceId: string): Decision {
    const target = this.resources.get(resourceId);
    if (target === undefined) {
      return { allowed: false, reason: { code: "unknown-resource", id: resourceId } };
    }
    if (principal.kind === "user" && principal.suspended) {
      return { allowed: false, reason: { code: "suspended" } };
    }
    if (principal.kind === "service" && !principal.scopes.includes(action)) {
      return { allowed: false, reason: { code: "out-of-scope", scopes: principal.scopes } };
    }

    const lineage = this.lineage(resourceId);

    // A deny anywhere on the path wins over every allow.
    for (const resource of lineage) {
      for (const grant of this.grants) {
        if (
          grant.effect === "deny" &&
          grant.resource === resource.id &&
          grant.actions.includes(action) &&
          matches(grant.subject, principal)
        ) {
          return { allowed: false, reason: { code: "explicit-deny", on: resource.id } };
        }
      }
    }

    // The strongest role the principal holds, with the nearest resource winning ties.
    let best: { role: Role; via: string; direct: boolean } | undefined;
    for (const resource of lineage) {
      for (const grant of this.grants) {
        if (grant.effect !== "allow" || grant.resource !== resource.id || !matches(grant.subject, principal)) {
          continue;
        }
        if (best === undefined || ROLE_RANK[grant.role] > ROLE_RANK[best.role]) {
          best = { role: grant.role, via: resource.id, direct: resource.id === resourceId };
        }
      }
    }
    if (best === undefined || !ROLE_ACTIONS[best.role].includes(action)) {
      return { allowed: false, reason: { code: "no-grant" } };
    }

    if (target.kind === "document") {
      if (target.confidential && !best.direct) {
        return { allowed: false, reason: { code: "confidential" } };
      }
      const writes = action === "edit" || action === "delete";
      if (writes && target.lockedBy !== null) {
        const holder = principal.kind === "user" && principal.id === target.lockedBy;
        if (!holder) {
          return { allowed: false, reason: { code: "locked", by: target.lockedBy } };
        }
      }
    }
    return { allowed: true, role: best.role, via: best.via };
  }

  allowedActions(principal: Principal, resourceId: string, all: readonly Action[]): Action[] {
    return all.filter((action) => this.decide(principal, action, resourceId).allowed);
  }

  whoCan(action: Action, resourceId: string, principals: readonly Principal[]): Principal[] {
    return principals.filter((principal) => this.decide(principal, action, resourceId).allowed);
  }
}
