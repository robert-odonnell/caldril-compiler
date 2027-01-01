import { CardError, formatCards, rankName } from "./cards.ts";
import type { Card } from "./cards.ts";
import { forEachCombination } from "./combinatorics.ts";

export type Category =
  | "high-card"
  | "pair"
  | "two-pair"
  | "three-of-a-kind"
  | "straight"
  | "flush"
  | "full-house"
  | "four-of-a-kind"
  | "straight-flush";

// Weakest first.
export const CATEGORIES: ReadonlyArray<Category> = [
  "high-card",
  "pair",
  "two-pair",
  "three-of-a-kind",
  "straight",
  "flush",
  "full-house",
  "four-of-a-kind",
  "straight-flush",
];

export function strength(category: Category): number {
  return CATEGORIES.indexOf(category);
}

function wrongCount(cards: ReadonlyArray<Card>, needed: string): CardError {
  return new CardError("wrong-count", formatCards(cards), cards.length, `a hand needs ${needed} cards`);
}

export interface HandValue {
  readonly category: Category;
  // The ranks that break a tie within the category, most significant first.
  readonly tiebreak: ReadonlyArray<number>;
  readonly cards: ReadonlyArray<Card>;
}

const WHEEL = (1 << 14) | (1 << 5) | (1 << 4) | (1 << 3) | (1 << 2);

// The top rank of a straight made of these ranks (one bit per rank), or zero. The ace of a wheel plays low.
function straightTop(rankBits: number): number {
  if (rankBits === WHEEL) {
    return 5;
  }
  const top = 31 - Math.clz32(rankBits);
  return rankBits === 31 << (top - 4) ? top : 0;
}

// Classifies five cards without sorting them. Among the ten pairs of cards, the number that share a
// rank tells the groups apart: 1 for a pair, 2 for two pair, 3 for three of a kind, 4 for a full
// house and 6 for four of a kind. Returns the category and, for a straight, its top rank (else zero).
function shapeOf(cards: ReadonlyArray<Card>): [Category, number] {
  if (cards.length !== 5) {
    throw wrongCount(cards, "exactly five");
  }
  let rankBits = 0;
  let sharedRanks = 0;
  let flush = true;
  for (let i = 0; i < 5; i++) {
    const card = cards[i];
    rankBits |= 1 << card.rank;
    flush = flush && card.suit === cards[0].suit;
    for (let j = i + 1; j < 5; j++) {
      if (cards[j].rank === card.rank) {
        sharedRanks += 1;
      }
    }
  }
  if (sharedRanks !== 0) {
    return [groupCategory(sharedRanks), 0];
  }
  const top = straightTop(rankBits);
  if (top !== 0) {
    return [flush ? "straight-flush" : "straight", top];
  }
  return [flush ? "flush" : "high-card", 0];
}

function groupCategory(sharedRanks: number): Category {
  switch (sharedRanks) {
    case 1:
      return "pair";
    case 2:
      return "two-pair";
    case 3:
      return "three-of-a-kind";
    case 4:
      return "full-house";
    default:
      return "four-of-a-kind";
  }
}

export function categoryOf(cards: ReadonlyArray<Card>): Category {
  return shapeOf(cards)[0];
}

export function evaluateFive(cards: ReadonlyArray<Card>): HandValue {
  const [category, top] = shapeOf(cards);
  if (top !== 0) {
    return { category, tiebreak: [top], cards: [...cards] };
  }
  // Larger groups first, then higher ranks: a full house compares its three before its pair.
  const counts = new Map<number, number>();
  for (const card of cards) {
    counts.set(card.rank, (counts.get(card.rank) ?? 0) + 1);
  }
  const groups = [...counts].sort((a, b) => (a[1] !== b[1] ? b[1] - a[1] : b[0] - a[0]));
  return { category, tiebreak: groups.map(([rank]) => rank), cards: [...cards] };
}

// Positive when `a` beats `b`, zero for a tie.
export function compareHands(a: HandValue, b: HandValue): number {
  if (a.category !== b.category) {
    return strength(a.category) - strength(b.category);
  }
  for (let i = 0; i < a.tiebreak.length; i++) {
    if (a.tiebreak[i] !== b.tiebreak[i]) {
      return a.tiebreak[i] - b.tiebreak[i];
    }
  }
  return 0;
}

// The best five-card hand among five, six or seven cards.
export function bestHand(cards: ReadonlyArray<Card>): HandValue {
  if (cards.length < 5 || cards.length > 7) {
    throw wrongCount(cards, "five to seven");
  }
  let best = evaluateFive(cards.slice(0, 5));
  forEachCombination(cards, 5, (five) => {
    const value = evaluateFive(five);
    if (compareHands(value, best) > 0) {
      best = value;
    }
  });
  return best;
}

export function describe(value: HandValue): string {
  const ranks = value.tiebreak;
  const high = rankName(ranks[0]);
  switch (value.category) {
    case "high-card":
      return `${high} high`;
    case "pair":
      return `pair of ${rankName(ranks[0], true)}`;
    case "two-pair":
      return `${rankName(ranks[0], true)} and ${rankName(ranks[1], true)}`;
    case "three-of-a-kind":
      return `three ${rankName(ranks[0], true)}`;
    case "straight":
      return `straight, ${high} high`;
    case "flush":
      return `flush, ${high} high`;
    case "full-house":
      return `${rankName(ranks[0], true)} full of ${rankName(ranks[1], true)}`;
    case "four-of-a-kind":
      return `four ${rankName(ranks[0], true)}`;
    case "straight-flush":
      return ranks[0] === 14 ? "royal flush" : `straight flush, ${high} high`;
    default: {
      const unreachable: never = value.category;
      return unreachable;
    }
  }
}
