import { created, HttpError, noContent, ok, type Method, type Request, type Response } from "Http/message.ts";
import { int, oneOf, text } from "Http/params.ts";
import { Server } from "Http/server.ts";
import { TaskStore, type Status } from "./tasks.ts";

const store = new TaskStore();
store.add("Write the parser", "compiler");
store.add("Fix the build", "ci", "urgent");

const server = new Server();
const statuses = ["open", "done"] as const satisfies readonly Status[];

server
  .route("/tasks")
  .get(({ query }) => {
    const tag = query.get("tag");
    const status = statuses.find(s => s === query.get("status"));
    return ok([...store.list({ ...(tag && { tag }), ...(status && { status }) })]);
  })
  .post(({ request }) => {
    const { title, tags = [] } = (request.body ?? {}) as { title?: string; tags?: string[] };
    if (!title?.trim()) throw new HttpError(422, "Invalid task", ["title is required"]);
    const task = store.add(title.trim(), ...tags);
    return created(task, `/tasks/${task.id}`);
  });

server
  .route("/tasks")
  .param(int("id"))
  .get((_, id) => ok(store.find(id) ?? fail(id)))
  .delete((_, id) => (store.remove(id) ? noContent : fail(id)));

server
  .route("/tasks")
  .param(int("id"))
  .param(oneOf("status", "open", "done"))
  .post(async (_, id, status) => {
    await Promise.resolve();
    return ok(store.update(id, { status }) ?? fail(id));
  });

server.route("/hello").param(text("name")).get((_, name) => ({ status: 200, body: `Hello, ${name}!` }));
server.route("/crash").get(() => {
  throw new TypeError("boom");
});

function fail(id: number): never {
  throw HttpError.notFound(`Task ${id}`);
}

const show = ({ status, body, headers }: Response) =>
  [status, body === undefined ? "-" : JSON.stringify(body), ...Object.entries(headers ?? {}).map(([k, v]) => `${k}=${v}`)].join(" ");

async function send(method: Method, url: string, body?: unknown): Promise<void> {
  const request: Request = { method, url, headers: new Map(), ...(body !== undefined && { body }) };
  console.log(`${method} ${url}: ${show(await server.handle(request))}`);
}

for (const line of server.describe()) console.log(line);
await send("GET", "/tasks");
await send("POST", "/tasks", { title: "  Ship it ", tags: ["urgent"] });
await send("POST", "/tasks", { title: " " });
await send("POST", "/tasks");
await send("GET", "/tasks?tag=urgent");
await send("POST", "/tasks/2/done");
await send("GET", "/tasks?tag=urgent&status=done");
await send("GET", "/tasks/2");
await send("DELETE", "/tasks/1");
await send("DELETE", "/tasks/1");
await send("PUT", "/tasks/2");
await send("GET", "/tasks/two");
await send("GET", "/hello/Ada%20L");
await send("GET", "/crash");
