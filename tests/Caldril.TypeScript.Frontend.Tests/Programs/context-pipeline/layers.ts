import { halt, layer, type Middleware } from "./middleware.ts";

export interface Incoming {
  readonly path: string;
  readonly headers: Readonly<Record<string, string | undefined>>;
}

export interface Session {
  readonly user: string;
  readonly plan: "free" | "pro";
}

const sessions: Record<string, Session | undefined> = {
  abc: { user: "ann", plan: "pro" },
  def: { user: "dan", plan: "free" },
};

const sleep = (ms: number) => new Promise<void>(done => setTimeout(done, ms));

export const requestId = (() => {
  let next = 0;
  return layer("requestId", (_: Incoming) => ({ id: `r${++next}` }));
})();

export const session = layer("session", async ({ headers }: Incoming) => {
  await sleep(1);
  const found = sessions[headers.cookie ?? ""];
  return found ? { session: found } : halt(401, "No session");
});

export function rateLimit(limit: number): Middleware<{ session: Session }, { remaining: number }> {
  const used = new Map<string, number>();
  return ({ session: { user, plan } }) => {
    const count = (used.get(user) ?? 0) + 1;
    used.set(user, count);
    const allowed = plan === "pro" ? limit * 2 : limit;
    return count > allowed ? halt(429, `${user} used ${count} of ${allowed}`) : { remaining: allowed - count };
  };
}

export const locale = (supported: readonly string[]) =>
  layer("locale", ({ headers }: Incoming) => {
    const selected = supported.find(l => headers["accept-language"]?.startsWith(l)) ?? supported.at(0);
    if (selected === undefined) throw new Error("No supported locales");
    return { locale: selected };
  });
