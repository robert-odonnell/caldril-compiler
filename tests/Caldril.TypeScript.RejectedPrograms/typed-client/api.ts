import { route, type Codec } from "Contract/contract.ts";

export interface Note {
  readonly id: number;
  readonly text: string;
  readonly writtenAt: Date;
}

type RawNote = Omit<Note, "writtenAt"> & { writtenAt: string };

const note: Codec<Note> = {
  encode: ({ writtenAt, ...rest }) => ({ ...rest, writtenAt: writtenAt.toISOString() }),
  decode: raw => {
    const { writtenAt, ...rest } = raw as RawNote;
    return { ...rest, writtenAt: new Date(writtenAt) };
  },
};

const listOf = <T>(item: Codec<T>): Codec<T[]> => ({
  encode: values => values.map(item.encode),
  decode: raw => (raw as unknown[]).map(item.decode),
});

const nothing: Codec<void> = { encode: () => undefined, decode: () => {} };

export const api = {
  listNotes: route<void, Note[]>({ verb: "GET", path: () => "/notes", output: listOf(note) }),
  getNote: route<{ id: number }, Note>({ verb: "GET", path: ({ id }) => `/notes/${id}`, output: note }),
  addNote: route<{ text: string; at: Date }, Note>({
    verb: "POST",
    path: () => "/notes",
    body: ({ text, at }) => ({ text, writtenAt: at.toISOString() }),
    output: note,
  }),
  removeNote: route<{ id: number }, void>({ verb: "DELETE", path: ({ id }) => `/notes/${id}`, output: nothing }),
};
