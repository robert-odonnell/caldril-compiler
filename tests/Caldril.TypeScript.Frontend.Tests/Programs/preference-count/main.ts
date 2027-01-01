import { papers, type Paper } from "./ballots.ts";
import { Table } from "./table.ts";

interface Round {
  number: number;
  votes: Map<string, number>;
  exhausted: number;
  outcome: string;
}

function countBallots(candidates: string[], papers: Paper[]): Round[] {
  const active = new Set(candidates);
  const accepted: Paper[] = [];
  for (const paper of papers) {
    if (
      paper.prefs.length === 0 ||
      new Set(paper.prefs).size !== paper.prefs.length ||
      paper.prefs.some((p) => !active.has(p))
    ) {
      console.log(
        `${paper.district}: invalid x${paper.count} [${paper.prefs.join(">")}]`,
      );
    } else accepted.push(paper);
  }
  const total = accepted.reduce((n, b) => n + b.count, 0);
  const rounds: Round[] = [];
  while (active.size > 0) {
    const votes = new Map<string, number>();
    for (const name of active) votes.set(name, 0);
    let exhausted = 0;
    for (const paper of accepted) {
      const first = paper.prefs.find((p) => active.has(p));
      if (first === undefined) exhausted += paper.count;
      else votes.set(first, votes.get(first)! + paper.count);
    }
    const ranked = [...active].sort((a, b) => {
      const difference = votes.get(b)! - votes.get(a)!;
      if (difference !== 0) return difference;
      // Break a tie on the most recent earlier count, then on published ballot order.
      for (let i = rounds.length - 1; i >= 0; i--) {
        const earlier = rounds[i].votes;
        const delta = earlier.get(b)! - earlier.get(a)!;
        if (delta !== 0) return delta;
      }
      return candidates.indexOf(a) - candidates.indexOf(b);
    });
    let outcome: string;
    const elected = votes.get(ranked[0])! > (total - exhausted) / 2;
    if (elected) outcome = "elect " + ranked[0];
    else if (total === exhausted) outcome = "no continuing votes";
    else {
      const last = ranked[ranked.length - 1];
      outcome = "exclude " + last;
      active.delete(last);
    }
    rounds.push({ number: rounds.length + 1, votes, exhausted, outcome });
    if (elected || exhausted === total) break;
  }
  return rounds;
}

function election(label: string, box: Paper[]): void {
  const candidates = ["Ash", "Elm", "Fir", "Yew"];
  console.log(label);
  const rounds = countBallots(candidates, box);
  const table = new Table<Round>([
    { title: "Count", value: (r) => String(r.number) },
    ...candidates.map((name) => ({
      title: name,
      value: (r: Round) => String(r.votes.get(name) ?? "-"),
    })),
    { title: "Exhausted", value: (r) => String(r.exhausted) },
    { title: "Action", value: (r) => r.outcome },
  ]);
  for (const r of rounds) table.add(r);
  console.log(table.render());
}

election(
  "East",
  papers.filter((p) => p.district === "east"),
);
election(
  "West",
  papers.filter((p) => p.district === "west"),
);
election("Combined", papers);

// A pairwise audit also counts preferences below the first surviving candidate.
// Missing names rank below every named candidate. Two missing names abstain on that comparison.
function headToHead(
  a: string,
  b: string,
  box: Paper[],
  candidates: string[],
): void {
  let left = 0,
    right = 0,
    abstain = 0;
  for (const paper of box) {
    const prefs = paper.prefs;
    if (
      prefs.length === 0 ||
      new Set(prefs).size !== prefs.length ||
      prefs.some((name) => !candidates.includes(name))
    )
      continue;
    const i = prefs.indexOf(a),
      j = prefs.indexOf(b);
    if (i === j) abstain += paper.count;
    else if (i >= 0 && (j < 0 || i < j)) left += paper.count;
    else right += paper.count;
  }
  console.log(`${a} vs ${b}: ${left}-${right}, ${abstain} abstained`);
}

const ballotOrder = ["Ash", "Elm", "Fir", "Yew"];

for (let i = 0; i < ballotOrder.length; i++) {
  for (const other of ballotOrder.slice(i + 1))
    headToHead(ballotOrder[i], other, papers, ballotOrder);
}
