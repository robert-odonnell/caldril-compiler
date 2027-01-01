// The members that generic code selects by a key, `item[key]` in `get<T, K extends keyof T>(item: T, key: K)`, where more
// than one project has a part in it. A project's generic code knows the types that its own calls give. A library's `get` is
// called with types of its caller, so each project adds what it knows before its first statement runs, and a member that a
// project's own part does not find is asked of these, in the order they were added (Lowering/Lowerer.KeyedMembers.cs).

type Read = (receiver: unknown, key: unknown, next: number) => unknown;
type Write = (receiver: unknown, key: unknown, value: unknown, next: number) => boolean;
type Copy = (receiver: unknown, next: number) => unknown;
type List = (receiver: unknown, witness: unknown, next: number) => unknown;

const reads: Read[] = [];
const writes: Write[] = [];
const lists: List[] = [];
const copies: Copy[] = [];

export function addKeyedMembers(read: Read, write: Write, list: List, copy: Copy): void {
  reads.push(read);
  writes.push(write);
  lists.push(list);
  copies.push(copy);
}

export function hasKeyedMembers(next: number): boolean {
  return next < reads.length;
}

export function readKeyedMember(receiver: unknown, key: unknown, next: number): unknown {
  const read = reads[next];
  return read(receiver, key, next + 1);
}

export function writeKeyedMember(receiver: unknown, key: unknown, value: unknown, next: number): boolean {
  const write = writes[next];
  return write(receiver, key, value, next + 1);
}

// The witness is an empty array of the type whose members are listed.
export function listKeyedMembers(receiver: unknown, witness: unknown, next: number): unknown {
  const list = lists[next];
  return list(receiver, witness, next + 1);
}

export function copyKeyedObject(receiver: unknown, next: number): unknown {
  const copy = copies[next];
  return copy(receiver, next + 1);
}
