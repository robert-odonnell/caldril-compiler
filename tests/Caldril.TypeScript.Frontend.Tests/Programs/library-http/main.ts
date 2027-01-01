import {
  caching, Client, DecodeError, encodeQuery, endpoint, field, HttpError, list, nothing, number, text,
  type Decoder, type HttpRequest, type HttpResponse, type Interceptor, type Transport,
} from "./client";

interface User { id: number; name: string; tags: string[] }

const user: Decoder<User> = (value) => ({
  id: field(value, "id", number),
  name: field(value, "name", text),
  tags: field(value, "tags", list(text)),
});

const api = {
  user: endpoint(`GET`, ({ id }: { id: number }) => `/users/${id}`, user),
  users: endpoint("GET", (query: { name?: string; tag?: string[]; limit?: number }) => `/users${encodeQuery({ ...query })}`, list(user)),
  create: endpoint("POST", (_: { name: string; tags: string[] }) => "/users", user, ({ name, tags }) => JSON.stringify({ name, tags })),
  remove: endpoint("DELETE", (id: number) => `/users/${id}`, nothing),
  broken: endpoint("GET", () => "/users/1", text),
};

class FakeServer implements Transport {
  readonly users: User[] = [{ id: 1, name: "Ada", tags: ["math"] }, { id: 2, name: "Grace", tags: ["navy", "math"] }];
  readonly seen: string[] = [];

  async send(request: HttpRequest): Promise<HttpResponse> {
    this.seen.push(`${request.method} ${request.url}`);
    const { url, headers, method, body = "null" } = request;
    const reply = (value: string, status = 200): HttpResponse => ({ status, body: value });
    const show = ({ id, name, tags }: User) => JSON.stringify({ id, name, tags });
    if (!Object.hasOwn(headers, "authorization")) return reply(`{"message":"Sign in"}`, 401);
    if (method === "POST") {
      const given: unknown = JSON.parse(body);
      const added = { id: this.users.length + 1, name: field(given, "name", text), tags: field(given, "tags", list(text)) };
      this.users.push(added);
      return reply(show(added), 201);
    }
    const [, id = ""] = /\/users\/(\d+)$/.exec(url) ?? [];
    if (id === "") return reply(`[${this.users.filter((each) => !url.includes("tag=") || each.tags.some((tag) => url.includes(`tag=${tag}`))).map(show).join()}]`);
    const index = this.users.findIndex((each) => each.id === Number(id));
    if (index < 0) return reply(JSON.stringify({ message: `No user ${id}`, code: 17 }), 404);
    if (method === "DELETE") {
      this.users.splice(index, 1);
      return { status: 204, body: "" };
    }
    return reply(show(this.users[index]));
  }
}

const server = new FakeServer();
let time = 0;
let token: string | undefined;
const lines: string[] = [];
const logging = (log: string[]): Interceptor => async (request, next) => {
  const response = await next(request);
  log.push(`${request.method} ${response.status}`);
  return response;
};
const client = new Client({
  baseUrl: "https://example.test/v1/",
  transport: server,
  headers: (): Record<string, string> => (token !== undefined ? { authorization: `Bearer ${token}` } : {}),
  interceptors: [logging(lines), caching(10, () => time)],
});

try {
  await client.call(api.user, { id: 1 });
} catch (error) {
  if (error instanceof HttpError) console.log(error.message, error.isClientError, field(error.details, "message", text));
}
token = "secret";
const ada = await client.call(api.user, { id: 1 });
console.log(ada.id, ada.name, ada.tags.join());
const found = await client.call(api.users, { tag: ["navy", "sea"], limit: 5, name: undefined });
console.log(found.map((each) => each.name).join());
const created = await client.call(api.create, { name: "Linus", tags: [] });
console.log(created.id, created.name, server.users.length);
await client.call(api.user, { id: 1 });
time = 11;
await client.call(api.user, { id: 1 });
console.log(await client.call(api.remove, 1));
await client.call(api.user, { id: 99 }).catch((error) => {
  if (error instanceof HttpError) console.log(error.status, field(error.details, "code", number));
});
time = 0;
await client.call(api.broken, undefined).catch((error) => console.log(error instanceof DecodeError, String(error)));
console.log(server.seen.map((line) => line.replace("https://example.test/v1", "")).join("\n"));
console.log(lines.join(", "));
console.log(encodeQuery({ q: "a b&c", page: 2, all: true, none: null, ids: [1, "x"] }));
