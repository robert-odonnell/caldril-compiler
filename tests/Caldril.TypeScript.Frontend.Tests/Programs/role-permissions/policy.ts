export type Decision = { readonly allowed: true; readonly by: string } | { readonly allowed: false; readonly reason: string };

export type Condition<Subject, Resource> = (subject: Subject, resource: Resource) => boolean;

/** The actions of each kind of resource, and the resource itself. */
export interface ResourceMap {
  [kind: string]: { actions: string; resource: unknown };
}

type Grant<Subject, R extends ResourceMap, K extends keyof R> = {
  readonly effect: "allow" | "deny";
  readonly kind: K;
  readonly actions: readonly R[K]["actions"][] | "*";
  readonly when: Condition<Subject, R[K]["resource"]> | undefined;
  readonly note?: string;
};

export class RoleBuilder<Subject, R extends ResourceMap> {
  readonly parents: string[] = [];
  readonly grants: { [K in keyof R]?: Grant<Subject, R, K>[] } = {};

  constructor(readonly name: string) {}

  inherits(roles: readonly RoleBuilder<Subject, R>[]): this {
    this.parents.push(...roles.map(role => role.name));
    return this;
  }

  can<K extends keyof R>(kind: K, actions: Grant<Subject, R, K>["actions"], when?: Condition<Subject, R[K]["resource"]>): this {
    return this.add(kind, { effect: "allow", kind, actions, when });
  }

  cannot<K extends keyof R>(kind: K, actions: Grant<Subject, R, K>["actions"], note: string, when?: Condition<Subject, R[K]["resource"]>): this {
    return this.add(kind, { effect: "deny", kind, actions, note, when });
  }

  check<K extends keyof R>(subject: Subject, action: R[K]["actions"], kind: K, resource: R[K]["resource"]): Decision | undefined {
    let allowed: Decision | undefined;
    const grants = this.grants[kind];
    if (!grants) return undefined;
    for (const { effect, actions, when, note } of grants) {
      if (actions !== "*" && !actions.includes(action)) continue;
      if (when && !when(subject, resource)) continue;
      if (effect === "deny") return { allowed: false, reason: note ?? `denied by ${this.name}` };
      allowed ??= { allowed: true, by: this.name };
    }
    return allowed;
  }

  private add<K extends keyof R>(kind: K, grant: Grant<Subject, R, K>): this {
    (this.grants[kind] ??= []).push(grant);
    return this;
  }
}

export class Policy<Subject extends { readonly roles: readonly string[] }, R extends ResourceMap> {
  private readonly roles = new Map<string, RoleBuilder<Subject, R>>();

  role(name: string): RoleBuilder<Subject, R> {
    const role = new RoleBuilder<Subject, R>(name);
    this.roles.set(name, role);
    return role;
  }

  check<K extends keyof R>(subject: Subject, action: R[K]["actions"], kind: K, resource: R[K]["resource"]): Decision {
    let allowed: Decision | undefined;
    for (const name of this.expand(subject.roles)) {
      const role = this.roles.get(name);
      if (role === undefined) continue;
      const decision = role.check(subject, action, kind, resource);
      if (!decision) continue;
      if (!decision.allowed) return decision;
      allowed ??= decision;
    }
    const label: unknown = kind;
    return allowed ?? { allowed: false, reason: `no role may ${action} this ${String(label)}` };
  }

  private *expand(names: readonly string[], seen = new Set<string>()): Generator<string> {
    for (const name of names) {
      const role = this.roles.get(name);
      if (!role || seen.has(name)) continue;
      seen.add(name);
      yield name;
      yield* this.expand(role.parents, seen);
    }
  }
}

export class ForbiddenError extends Error {
  constructor(action: string, reason: string) {
    super(`Cannot ${action}: ${reason}`);
    this.name = "ForbiddenError";
  }
}
