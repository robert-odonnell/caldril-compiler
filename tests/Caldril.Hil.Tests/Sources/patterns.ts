export function pick({ a, b: [c, ...d], ...rest }: { a: number; b: string[]; e: boolean }, f = a) {
  const { length } = d;
  let x = 1, y = 2;
  [x, y] = [y, x];
  return { a, c, length, rest, f, x, y };
}

interface Tree { value?: { text: string }; next?: Tree; find?(id: string): Tree | undefined }
export const text = (t: Tree) => t.next?.value?.text.trim() ?? "none";
export const found = (t: Tree) => t.find?.("a")?.next;
export function fill(t: Tree) {
  t.next ??= {};
  t.next.value ||= { text: "" };
}
// What a place is part of is worked out once, however the assignment turns out.
declare function made(): { count?: number; list: number[] };
export function once() {
  made().count ??= 1;
  made().list[made().list.length - 1] += 2;
}
