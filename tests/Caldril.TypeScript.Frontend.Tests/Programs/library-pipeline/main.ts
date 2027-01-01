import { Application, compose, Failure, timing, type Context, type Middleware } from "./pipeline";

interface State { user?: string; readonly trail: string[] }
type Ctx = Context<State>;

let tick = 0;
const trace = (name: string): Middleware<Ctx> => async ({ state }, next) => {
  state.trail.push(`>${name}`);
  await next();
  state.trail.push(`<${name}`);
};

const authenticate: Middleware<Ctx> = async (context, next) => {
  const [, user = ""] = /user=(\w+)/.exec(context.path) ?? [];
  if (user === "") throw new Failure(401, "Who are you?");
  context.state.user = user;
  await Promise.resolve();
  return next();
};

const post = trace("post");
const onlyPost: Middleware<Ctx> = (context, next) => context.method === "POST" ? post(context, next) : next();
const app = new Application<State>((): State => ({ trail: [] }))
  .use(timing(() => ++tick))
  .use(trace("a"))
  .use(onlyPost)
  .use("/admin", authenticate)
  .use(trace("b"))
  .use(async (context, next) => {
    if (context.path === "/crash") throw new Error("a string");
    if (context.path === "/twice") {
      await next();
      await next();
    }
    if (context.path.startsWith("/admin")) context.body = `hello ${context.state.user}`;
    else await next();
  })
  .use(async (context) => {
    if (context.path === "/") context.body = "index";
  });

const stop = app.onError((error, { path }) => console.log("!", path, error.message));

for (const [method, path] of [["GET", "/"], ["POST", "/none"], ["GET", "/admin?user=ann"], ["GET", "/admin"], ["GET", "/crash"], ["GET", "/twice"]] as const) {
  const { status, body, headers, state } = await app.handle(method, path);
  console.log(status, body ?? "-", headers.get("x-time"), state.trail.join(""));
}
stop();
console.log((await app.handle("GET", "/crash")).status);

const log: string[] = [];
const numbers = compose<{ n: number }>([
  async (c, next) => { c.n += 1; await next(); c.n *= 2; },
  (c, next) => { log.push(`n=${c.n}`); return next(); },
  async (c) => { c.n += 10; },
]);
const context = { n: 1 };
await numbers(context, async () => { log.push("never"); });
console.log(context.n, log.join());
const all = await Promise.all(["/", "/admin?user=bo", "/x"].map((path) => app.handle("GET", path)));
console.log(all.map(({ status, state }) => `${status}${state.user ?? ""}`).join(" "));
