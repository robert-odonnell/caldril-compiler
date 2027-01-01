import type { Card } from "./cards.ts";
import { choose, forEachCombination } from "./combinatorics.ts";
import { CATEGORIES, categoryOf } from "./evaluate.ts";
import type { Category } from "./evaluate.ts";

export type Tally = Map<Category, number>;

function emptyTally(): Tally {
  const tally: Tally = new Map<Category, number>();
  for (const category of CATEGORIES) {
    tally.set(category, 0);
  }
  return tally;
}

// Classifies every five-card hand that can be drawn from the cards.
export function countHands(cards: ReadonlyArray<Card>): Tally {
  const tally = emptyTally();
  forEachCombination(cards, 5, (hand) => {
    const category = categoryOf(hand);
    tally.set(category, (tally.get(category) ?? 0) + 1);
  });
  return tally;
}

// How many five-card hands of each category a deck holds, by counting arguments. The deck has four
// suits and every rank from `lowestRank` to the ace; the wheel is a straight only when it has a two.
export function expectedHands(lowestRank: number): Tally {
  const ranks = 14 - lowestRank + 1;
  const straights = ranks - 4 + (lowestRank === 2 ? 1 : 0);
  const suitings = 4 * 4 * 4 * 4 * 4;
  const rankSets = choose(ranks, 5);
  const tally = emptyTally();
  tally.set("straight-flush", straights * 4);
  tally.set("four-of-a-kind", ranks * (ranks - 1) * 4);
  tally.set("full-house", ranks * choose(4, 3) * (ranks - 1) * choose(4, 2));
  tally.set("flush", (rankSets - straights) * 4);
  tally.set("straight", straights * (suitings - 4));
  tally.set("three-of-a-kind", ranks * choose(4, 3) * choose(ranks - 1, 2) * 4 * 4);
  tally.set("two-pair", choose(ranks, 2) * choose(4, 2) * choose(4, 2) * (ranks - 2) * 4);
  tally.set("pair", ranks * choose(4, 2) * choose(ranks - 1, 3) * 4 * 4 * 4);
  tally.set("high-card", (rankSets - straights) * (suitings - 4));
  return tally;
}

export function totalOf(tally: ReadonlyMap<Category, number>): number {
  let total = 0;
  for (const count of tally.values()) {
    total += count;
  }
  return total;
}

export function grouped(value: number): string {
  const digits = String(value);
  const parts: string[] = [];
  for (let end = digits.length; end > 0; end -= 3) {
    parts.unshift(digits.slice(Math.max(0, end - 3), end));
  }
  return parts.join(",");
}
