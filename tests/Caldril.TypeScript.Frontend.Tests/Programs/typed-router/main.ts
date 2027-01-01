import { Router, type Method } from "./routing/router.ts";
import { registerTasks } from "./tasks.ts";

const router = new Router();
const one = registerTasks(router);
router.route("/health", { GET: async () => ({ ok: true }) });
router.route("/lists/inbox/tasks", { DELETE: async () => { throw new Error("inbox is locked"); } });
router.route("/files/*", { GET: async ({ path }) => path.slice("/files/".length).split("/") });

for (const line of router.describe()) console.log(line);

async function show(method: Method, path: string, body?: unknown): Promise<void> {
  const { status, headers, body: result } = await router.dispatch(method, path, body);
  const type = headers.get("content-type") === "application/json" ? "" : " !";
  const allow = headers.has("allow") ? ` (allow: ${headers.get("allow")})` : "";
  console.log(`${status}${type} ${method} ${path}${allow} ${JSON.stringify(result)}`);
}

await show("GET", "/health");
await show("POST", "/lists/home/tasks", { title: "Water the plants", tags: ["green", 7] });
await show("POST", "/lists/home/tasks", { title: "Fix the door" });
await show("POST", "/lists/inbox/tasks", { title: "Read mail" });
await show("POST", "/lists/home/tasks", { title: "  " });
await show("POST", "/lists/home/tasks");
await show("GET", "/lists/home/tasks");
await show("PUT", one.build({ list: "home", id: "t2" }), { status: "done" });
await show("DELETE", "/lists/home/tasks/t1");
await show("GET", "/lists/home/tasks/t1");
await show("GET", "/lists/inbox/tasks/t2");
await show("DELETE", "/lists/inbox/tasks");
await show("DELETE", "/lists/home/tasks");
await show("GET", "/files/a/b%20c/d.txt");
await show("GET", "/nowhere");
console.log(one.match("/lists/a%2Fb/tasks/9")?.list, one.match("/lists/a") === null ? "null" : "matched", one.build({ list: "a/b", id: "é" }));
