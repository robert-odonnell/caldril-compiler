export type Suit = "s" | "h" | "d" | "c";

export const SUITS: ReadonlyArray<Suit> = ["s", "h", "d", "c"];

// Ranks are 2 to 14: a jack is 11, a queen 12, a king 13 and an ace 14.
export interface Card {
  readonly rank: number;
  readonly suit: Suit;
}

export type CardErrorKind = "bad-rank" | "bad-suit" | "duplicate" | "wrong-count";

export class CardError extends Error {
  readonly kind: CardErrorKind;
  readonly text: string;
  // Which card of a list was wrong, counted from one; for a wrong count, how many cards there were.
  readonly position: number;

  constructor(kind: CardErrorKind, text: string, position: number, detail: string) {
    super(kind === "wrong-count" ? `"${text}": ${detail}` : `card ${position} "${text}": ${detail}`);
    this.name = "CardError";
    this.kind = kind;
    this.text = text;
    this.position = position;
  }
}

const RANK_SYMBOLS = "23456789TJQKA";
const RANK_NAMES: ReadonlyArray<string> = [
  "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "jack", "queen", "king", "ace",
];

export function rankName(rank: number, plural: boolean = false): string {
  const name = RANK_NAMES[rank - 2];
  if (!plural) {
    return name;
  }
  return name === "six" ? "sixes" : `${name}s`;
}

export function formatCard(card: Card): string {
  return `${RANK_SYMBOLS[card.rank - 2]}${card.suit}`;
}

export function formatCards(cards: ReadonlyArray<Card>): string {
  return cards.map(formatCard).join(" ");
}

// Reads "As", "td" or "10h": a rank symbol and a suit letter, in either case.
export function parseCard(text: string, position: number = 1): Card {
  const rankText = text.slice(0, -1).toUpperCase();
  const suitText = text.slice(-1).toLowerCase();
  const rank = rankText === "10" ? 10 : rankText.length === 1 ? RANK_SYMBOLS.indexOf(rankText) + 2 : 1;
  if (rank < 2) {
    throw new CardError("bad-rank", text, position, `no rank "${rankText}"`);
  }
  const suit = SUITS.find((candidate) => candidate === suitText);
  if (suit === undefined) {
    throw new CardError("bad-suit", text, position, `no suit "${suitText}"`);
  }
  return { rank, suit };
}

export function parseCards(text: string, expected?: number): Card[] {
  const tokens = text.split(" ").filter((token) => token !== "");
  const cards: Card[] = [];
  const seen = new Set<string>();
  tokens.forEach((token, index) => {
    const card = parseCard(token, index + 1);
    const key = formatCard(card);
    if (seen.has(key)) {
      throw new CardError("duplicate", token, index + 1, `${key} was already given`);
    }
    seen.add(key);
    cards.push(card);
  });
  if (expected !== undefined && cards.length !== expected) {
    throw new CardError("wrong-count", text, cards.length, `expected ${expected} cards, read ${cards.length}`);
  }
  return cards;
}

// Park-Miller's generator: integers stay below 2^31 and every product below 2^53.
export class Lcg {
  private state: number;

  constructor(seed: number) {
    this.state = (seed % 2147483646) + 1;
  }

  next(): number {
    this.state = (this.state * 48271) % 2147483647;
    return this.state;
  }

  below(bound: number): number {
    return this.next() % bound;
  }
}

export class DeckError extends Error {
  readonly requested: number;
  readonly remaining: number;

  constructor(requested: number, remaining: number) {
    super(`cannot deal ${requested} cards from the ${remaining} left`);
    this.name = "DeckError";
    this.requested = requested;
    this.remaining = remaining;
  }
}

export class Deck {
  private readonly cards: Card[] = [];
  private next = 0;

  // A full deck from the lowest rank up to the ace: 52 cards from 2, 20 from 10.
  constructor(lowestRank: number = 2) {
    for (const suit of SUITS) {
      for (let rank = lowestRank; rank <= 14; rank++) {
        this.cards.push({ rank, suit });
      }
    }
  }

  get remaining(): number {
    return this.cards.length - this.next;
  }

  get all(): ReadonlyArray<Card> {
    return this.cards;
  }

  // Gathers every card and shuffles them (Fisher-Yates, from the last card down).
  shuffle(random: Lcg): void {
    this.next = 0;
    for (let i = this.cards.length - 1; i > 0; i--) {
      const j = random.below(i + 1);
      const held = this.cards[i];
      this.cards[i] = this.cards[j];
      this.cards[j] = held;
    }
  }

  deal(count: number): Card[] {
    if (count > this.remaining) {
      throw new DeckError(count, this.remaining);
    }
    const dealt = this.cards.slice(this.next, this.next + count);
    this.next += count;
    return dealt;
  }
}
