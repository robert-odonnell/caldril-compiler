import type { Reply, Wire } from "Contract/client.ts";

type Stored = { id: number; text: string; writtenAt: string };

/** A server in memory, which fails every third call. */
export class Backend {
  readonly log: string[] = [];
  private notes: Stored[] = [{ id: 1, text: "first", writtenAt: "2024-01-02T03:04:05.000Z" }];
  private calls = 0;

  handle = async ({ verb, path, body, headers }: Wire): Promise<Reply> => {
    this.calls += 1;
    this.log.push(`${this.calls} ${verb} ${path} ${headers.authorization ?? "anonymous"}`);
    if (this.calls % 3 === 0) return { status: 503, text: "try again" };
    const [, , id] = path.split("/");
    const at = this.notes.findIndex(n => n.id === Number(id));
    switch (verb) {
      case "GET":
        if (id === undefined) return json(200, this.notes);
        return at < 0 ? { status: 404, text: `no note ${id}` } : json(200, this.notes[at]);
      case "POST": {
        const added: Stored = { id: Math.max(0, ...this.notes.map(n => n.id)) + 1, ...(JSON.parse(body ?? "{}") as Omit<Stored, "id">) };
        this.notes = [...this.notes, added];
        return json(201, added);
      }
      case "DELETE":
        if (at < 0) return { status: 404, text: `no note ${id}` };
        this.notes.splice(at, 1);
        return { status: 204, text: "" };
    }
  };
}

const json = (status: number, value: unknown): Reply => ({ status, text: JSON.stringify(value) });
