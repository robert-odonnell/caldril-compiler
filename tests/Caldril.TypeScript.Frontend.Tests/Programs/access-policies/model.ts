export type Action = "read" | "comment" | "edit" | "share" | "delete" | "administer";

export const ACTIONS: readonly Action[] = ["read", "comment", "edit", "share", "delete", "administer"];

export type Role = "viewer" | "commenter" | "editor" | "owner";

export const ROLE_ACTIONS: Record<Role, readonly Action[]> = {
  viewer: ["read"],
  commenter: ["read", "comment"],
  editor: ["read", "comment", "edit", "share"],
  owner: ["read", "comment", "edit", "share", "delete", "administer"],
};

export type Principal =
  | { readonly kind: "user"; readonly id: string; readonly groups: readonly string[]; readonly suspended: boolean }
  | { readonly kind: "service"; readonly id: string; readonly scopes: readonly Action[] }
  | { readonly kind: "anonymous" };

export type Resource =
  | { readonly kind: "folder"; readonly id: string; readonly parent: string | null }
  | {
      readonly kind: "document";
      readonly id: string;
      readonly parent: string;
      readonly confidential: boolean;
      readonly lockedBy: string | null;
    };

// Who a grant is for.
export type Subject =
  | { readonly kind: "user"; readonly id: string }
  | { readonly kind: "group"; readonly name: string }
  | { readonly kind: "service"; readonly id: string }
  | { readonly kind: "everyone" };

export type Grant =
  | { readonly effect: "allow"; readonly subject: Subject; readonly resource: string; readonly role: Role }
  | { readonly effect: "deny"; readonly subject: Subject; readonly resource: string; readonly actions: readonly Action[] };

export type Decision =
  | { readonly allowed: true; readonly role: Role; readonly via: string }
  | { readonly allowed: false; readonly reason: DenialReason };

export type DenialReason =
  | { readonly code: "suspended" }
  | { readonly code: "no-grant" }
  | { readonly code: "explicit-deny"; readonly on: string }
  | { readonly code: "out-of-scope"; readonly scopes: readonly Action[] }
  | { readonly code: "confidential" }
  | { readonly code: "locked"; readonly by: string }
  | { readonly code: "unknown-resource"; readonly id: string };

export function principalName(principal: Principal): string {
  switch (principal.kind) {
    case "user":
      return principal.id;
    case "service":
      return "svc:" + principal.id;
    case "anonymous":
      return "anonymous";
  }
}

export function subjectName(subject: Subject): string {
  switch (subject.kind) {
    case "user":
      return "user " + subject.id;
    case "group":
      return "group " + subject.name;
    case "service":
      return "service " + subject.id;
    case "everyone":
      return "everyone";
  }
}

export function explain(reason: DenialReason): string {
  switch (reason.code) {
    case "suspended":
      return "the account is suspended";
    case "no-grant":
      return "no grant applies";
    case "explicit-deny":
      return "denied on " + reason.on;
    case "out-of-scope":
      return "the token is limited to " + (reason.scopes.length === 0 ? "nothing" : reason.scopes.join("+"));
    case "confidential":
      return "confidential documents need a direct grant";
    case "locked":
      return "locked by " + reason.by;
    case "unknown-resource":
      return "there is no " + reason.id;
  }
}
