import type { BaseContext } from "Web/endpoint.ts";
import { problem, type Problem } from "Web/problem.ts";

export interface User {
  readonly id: number;
  readonly name: string;
  readonly roles: readonly string[];
}

const users = new Map<string, User>([
  ["t-ada", { id: 1, name: "Ada", roles: ["admin", "editor"] }],
  ["t-bob", { id: 2, name: "Bob", roles: ["reader"] }],
]);

const delay = (ms: number) => new Promise<void>(resolve => setTimeout(resolve, ms));

export async function authenticate({ request }: BaseContext): Promise<{ user: User } | Problem> {
  await delay(1);
  const token = request.headers["authorization"]?.replace("Bearer ", "");
  const user = token ? users.get(token) : undefined;
  return user ? { user } : problem(401, "Not signed in");
}

export function requireRole(role: string) {
  return function requireRole({ user }: { user: User }): { role: string } | Problem {
    return user.roles.includes(role) ? { role } : problem(403, "Forbidden", `${user.name} is not ${role}`);
  };
}

export const timing = async (_: BaseContext) => ({ startedAt: 100 });
