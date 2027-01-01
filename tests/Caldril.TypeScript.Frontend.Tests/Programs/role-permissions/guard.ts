import { ForbiddenError, type Policy, type ResourceMap } from "./policy.ts";

export class Guard<S extends { readonly roles: readonly string[] }, R extends ResourceMap> {
  constructor(private readonly policy: Policy<S, R>, private readonly subject: S) {}

  can<K extends keyof R>(action: R[K]["actions"], kind: K, resource: R[K]["resource"]): boolean {
    return this.policy.check(this.subject, action, kind, resource).allowed;
  }

  require<K extends keyof R>(action: R[K]["actions"], kind: K, resource: R[K]["resource"]): void {
    const decision = this.policy.check(this.subject, action, kind, resource);
    if (!decision.allowed) throw new ForbiddenError(action, decision.reason);
  }

  filter<K extends keyof R>(action: R[K]["actions"], kind: K, resources: readonly R[K]["resource"][]): R[K]["resource"][] {
    const result: R[K]["resource"][] = [];
    for (const resource of resources) {
      if (this.can(action, kind, resource)) result.push(resource);
    }
    return result;
  }
}

export function guardFor<S extends { readonly roles: readonly string[] }, R extends ResourceMap>(policy: Policy<S, R>, subject: S): Guard<S, R> {
  return new Guard<S, R>(policy, subject);
}
