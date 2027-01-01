import { ApiError, bearer, createClient, retry } from "Contract/client.ts";
import type { InputOf, OutputOf } from "Contract/contract.ts";
import { api, type Note } from "./api.ts";
import { Backend } from "./backend.ts";

const backend = new Backend();
let token = 0;
const client = createClient(api, { transport: backend.handle, interceptors: [bearer(() => `t${++token}`), retry(1)] });
const plain = createClient(api, { transport: backend.handle });

const show = ({ id, text, writtenAt }: Note) => `#${id} ${text} (${writtenAt.toISOString().slice(0, 10)})`;

const draft: InputOf<typeof api.addNote> = { text: "second", at: new Date(Date.UTC(2024, 5, 7)) };
const added: OutputOf<typeof api.addNote> = await client.addNote(draft);
console.log("added", show(added), added.writtenAt instanceof Date);
console.log("list", (await client.listNotes()).map(show).join(", "));
console.log("one", show(await client.getNote({ id: 1 })));
await client.removeNote({ id: 1 });
console.log("left", (await client.listNotes()).length);

async function attempt<T>(label: string, run: () => Promise<T>): Promise<T | undefined> {
  try {
    return await run();
  } catch (error) {
    if (!(error instanceof ApiError)) throw error;
    console.log(label, `${error.name}: ${error.message}`, error.retryable ? "(retryable)" : "");
    return undefined;
  }
}

const missing = await attempt("get", () => client.getNote({ id: 99 }));
console.log(missing?.text ?? "nothing");
for (let i = 0; i < 3; i++) await attempt(`plain ${i}`, async () => console.log(`plain ${i}`, (await plain.listNotes()).length));
await attempt("remove", () => plain.removeNote({ id: 5 }));

console.log(Object.keys(client).join(" "));
for (const line of backend.log) console.log(line);
