import { endpoint, type Endpoint, type Request } from "Web/endpoint.ts";
import { problem } from "Web/problem.ts";
import { integer, oneOf, optional, text, withDefault } from "Web/spec.ts";
import { authenticate, requireRole, timing } from "./middleware.ts";

const books = [
  { id: 1, title: "Emma", year: 1815 },
  { id: 2, title: "Dracula", year: 1897 },
  { id: 3, title: "Ulysses", year: 1922 },
  { id: 4, title: "Walden", year: 1854 },
];

const listBooks = endpoint("/books")
  .query({ page: withDefault(integer, 1), size: withDefault(integer, 2), sort: oneOf("title", "year"), after: optional(integer) })
  .use(timing)
  .get(({ query, startedAt }) => {
    const { page, size, sort, after } = query;
    const found = books
      .filter(book => after === undefined || book.year > after)
      .toSorted((a, b) => (sort === "year" ? a.year - b.year : a.title.localeCompare(b.title)));
    return { items: found.slice((page - 1) * size, page * size), total: found.length, startedAt };
  });

const addBook = endpoint("/books")
  .headers({ "x-client": text })
  .use(authenticate)
  .use(requireRole("editor"))
  .post(async ({ request, user, headers, role }) => {
    const { title } = JSON.parse(request.body ?? "{}") as { title?: string };
    if (!title) return problem(422, "No title");
    if (title === "boom") throw new Error("disk full");
    return { id: books.length + 1, title, by: user.name, as: role, client: headers["x-client"] };
  });

const endpoints: Endpoint[] = [listBooks, addBook];

async function send(method: string, path: string, init: Partial<Omit<Request, "method" | "path">> = {}): Promise<void> {
  const target = endpoints.find(e => e.method === method && e.path === path);
  if (!target) {
    console.log(`${method} ${path} -> 404`);
    return;
  }
  const { status, body } = await target.handle({ method, path, query: {}, headers: {}, ...init });
  console.log(`${method} ${path} -> ${status} ${body}`);
}

for (const { method, path, steps } of endpoints) console.log(`${method} ${path}: ${steps.join(" > ")}`);
await send("GET", "/books", { query: { sort: "title" } });
await send("GET", "/books", { query: { sort: "year", page: "2", size: "1", after: "1850" } });
await send("GET", "/books", { query: { sort: "size", page: "x" } });
const ada = { authorization: "Bearer t-ada", "x-client": "cli" };
await send("POST", "/books", { headers: ada, body: JSON.stringify({ title: "Persuasion" }) });
await send("POST", "/books", { headers: ada, body: "{}" });
await send("POST", "/books", { headers: ada, body: `{"title":"boom"}` });
await send("POST", "/books", { headers: { ...ada, authorization: "Bearer t-bob" } });
await send("POST", "/books", { headers: { "x-client": "web" } });
await send("POST", "/books");
await send("DELETE", "/books");
