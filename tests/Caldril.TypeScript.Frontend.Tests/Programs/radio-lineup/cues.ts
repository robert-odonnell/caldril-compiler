import type { Segment, Cut } from "./catalog.ts";

interface Cue {
  start: number;
  end: number;
  title: string;
  kind: "track" | "ident" | "continuity";
}

function clock(minute: number): string {
  const hour = Math.floor(minute / 60) % 24;
  const minutes = minute % 60;
  return String(hour).padStart(2, "0") + ":" + String(minutes).padStart(2, "0");
}

export function cueSheet(
  groups: Segment[],
  titles: string[],
  start: number,
  slot: number,
): void {
  const cues: Cue[] = [];
  const library = new Map<string, Cut>();
  for (const g of groups) {
    for (const cut of g.cuts) {
      const title = g.artist + " / " + cut.title;
      if (library.has(title)) throw new Error("duplicate recording " + title);
      library.set(title, cut);
    }
  }
  let cursor = start;
  const add = (kind: Cue["kind"], title: string, minutes: number): void => {
    const end = cursor + minutes;
    if (end > start + slot) throw new Error("programme overruns junction");
    cues.push({ kind, title, start: cursor, end });
    cursor = end;
  };
  for (const title of titles) {
    const cut = library.get(title);
    if (cut === undefined) throw new Error("missing recording " + title);
    if (cues.length > 0) add("ident", "station ID", 1);
    add("track", title, cut.minutes);
  }
  if (cursor < start + slot)
    add("continuity", "announcer", start + slot - cursor);
  const totals = new Map<string, number>();
  console.log("transmission " + clock(start) + "-" + clock(start + slot));
  for (const c of cues) {
    totals.set(c.kind, (totals.get(c.kind) ?? 0) + c.end - c.start);
    console.log(`  ${clock(c.start)}-${clock(c.end)} ${c.title}`);
  }
  console.log(
    `music ${totals.get("track") ?? 0}, idents ${totals.get("ident") ?? 0}, continuity ${totals.get("continuity") ?? 0} minutes`,
  );
}
