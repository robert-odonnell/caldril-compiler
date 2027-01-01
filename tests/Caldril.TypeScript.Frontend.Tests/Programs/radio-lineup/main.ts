import { cueSheet } from "./cues.ts";
import { catalogue, type Cut, type Segment } from "./catalog.ts";

interface Position {
  score: number;
  previous: number;
  track: Cut | null;
}

interface Plan {
  score: number;
  minutes: number;
  titles: string[];
}
// Each layer represents one artist. A transition includes the station ID between consecutive tracks.
function lineup(segments: Segment[], budget: number): Plan | null {
  const layers: Map<number, Position>[] = [
    new Map<number, Position>([[0, { score: 0, previous: 0, track: null }]]),
  ];
  for (const group of segments) {
    const prior = layers[layers.length - 1];
    const next = new Map<number, Position>();
    const offer = (minute: number, position: Position): void => {
      const best = next.get(minute);
      if (
        minute <= budget &&
        (best === undefined || best.score < position.score)
      )
        next.set(minute, position);
    };
    for (const [minute, pos] of prior) {
      if (!group.mandatory)
        offer(minute, { score: pos.score, previous: minute, track: null });
      for (const track of group.cuts) {
        offer(minute + track.minutes + (minute === 0 ? 0 : 1), {
          score: pos.score + track.points,
          previous: minute,
          track,
        });
      }
    }
    layers.push(next);
  }
  const last = layers[layers.length - 1];
  let end: number | undefined;
  for (const [minute, pos] of last) {
    if (
      end === undefined ||
      pos.score > last.get(end)!.score ||
      (pos.score === last.get(end)!.score && minute < end)
    )
      end = minute;
  }
  if (end === undefined) return null;
  let cursor = end;
  const titles: string[] = [];
  for (let i = segments.length; i > 0; i--) {
    const pos = layers[i].get(cursor)!;
    if (pos.track !== null)
      titles.push(segments[i - 1].artist + " / " + pos.track.title);
    cursor = pos.previous;
  }
  return {
    score: last.get(end)!.score,
    minutes: end,
    titles: titles.reverse(),
  };
}

function report(name: string, groups: Segment[], durations: number[]): void {
  console.log(name);
  let previous: Plan | null = null;
  for (const minutes of durations) {
    const schedule = lineup(groups, minutes);
    if (schedule === null) {
      console.log(`${minutes} min: required tracks won't fit`);
      continue;
    }
    console.log(
      `${minutes} min: ${schedule.minutes} used, score ${schedule.score}: ${schedule.titles.join(" | ")}`,
    );
    if (previous !== null) {
      const dropped = previous.titles.filter(
        (t) => !schedule.titles.includes(t),
      );
      const added = schedule.titles.filter(
        (t) => !previous!.titles.includes(t),
      );
      console.log(`  revise: -[${dropped.join(", ")}] +[${added.join(", ")}]`);
    }
    previous = schedule;
  }
}

report("weekday", catalogue, [4, 6, 8, 10, 12, 15, 18, 21]);

const live = catalogue.map((g) => ({
  ...g,
  cuts: g.cuts.filter((c) => !c.title.includes("edit")),
  mandatory: g.mandatory || g.artist === "Strand",
}));

report("live edition", live, [10, 13, 16, 19, 23]);

function broadcast(start: number, end: number, groups: Segment[]): void {
  const budget = end - start;
  const chosen = lineup(groups, budget);
  if (chosen === null) {
    console.log("schedule unavailable");
    return;
  }
  cueSheet(groups, chosen.titles, start, budget);
}
// On the repeat broadcast two long performances are unavailable. Retain one cut per artist.
function repeatEdition(groups: Segment[], withdrawn: Set<string>): Segment[] {
  return groups.map((group) => ({
    artist: group.artist,
    mandatory: group.mandatory,
    cuts: group.cuts.filter((cut) => !withdrawn.has(cut.title)),
  }));
}

broadcast(18 * 60 + 47, 19 * 60 + 5, catalogue);

const repeat = repeatEdition(catalogue, new Set(["Reed (live)", "Flume"]));

broadcast(23 * 60 + 52, 24 * 60 + 7, repeat);

function alternateCuts(groups: Segment[], budget: number): void {
  const original = lineup(groups, budget);
  if (original === null) return;
  // Identify recordings whose loss would force a material change to this broadcast.
  for (const title of original.titles) {
    const available = groups.map((g) => ({
      ...g,
      cuts: g.cuts.filter((c) => g.artist + " / " + c.title !== title),
    }));
    const fallback = lineup(available, budget);
    if (fallback === null) console.log(title + ": no replacement schedule");
    else {
      const introduced = fallback.titles.filter(
        (t) => !original.titles.includes(t),
      );
      console.log(
        `without ${title}: lose ${original.score - fallback.score} points, bring in [${introduced.join(", ")}]`,
      );
    }
  }
}

alternateCuts(catalogue, 15);
