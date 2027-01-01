import { CardError, formatCard } from "./cards.ts";
import type { Card, Deck } from "./cards.ts";
import { bestHand, compareHands } from "./evaluate.ts";
import type { HandValue } from "./evaluate.ts";

export interface Seat {
  readonly name: string;
  readonly hole: ReadonlyArray<Card>;
}

export interface Standing {
  readonly seat: Seat;
  readonly best: HandValue;
  readonly won: number;
}

function refuseDuplicates(cards: ReadonlyArray<Card>): void {
  const seen = new Set<string>();
  cards.forEach((card, index) => {
    const key = formatCard(card);
    if (seen.has(key)) {
      throw new CardError("duplicate", key, index + 1, `${key} is on the table twice`);
    }
    seen.add(key);
  });
}

// Ranks the seats on the board and shares the pot among the best hands. A pot that does not divide
// evenly gives its odd chips, one each, to the winners nearest the front of the seat list.
export function showdown(board: ReadonlyArray<Card>, seats: ReadonlyArray<Seat>, pot: number): Standing[] {
  if (seats.length === 0) {
    throw new Error("a showdown needs at least one seat");
  }
  refuseDuplicates([...board, ...seats.flatMap((seat) => [...seat.hole])]);
  const hands = seats.map((seat) => bestHand([...seat.hole, ...board]));
  let top = hands[0];
  for (const hand of hands) {
    if (compareHands(hand, top) > 0) {
      top = hand;
    }
  }
  const winners = hands.filter((hand) => compareHands(hand, top) === 0).length;
  const share = Math.floor(pot / winners);
  let oddChips = pot - share * winners;
  return seats.map((seat, index) => {
    const best = hands[index];
    if (compareHands(best, top) !== 0) {
      return { seat, best, won: 0 };
    }
    const extra = oddChips > 0 ? 1 : 0;
    oddChips -= extra;
    return { seat, best, won: share + extra };
  });
}

export interface Round {
  readonly board: ReadonlyArray<Card>;
  readonly standings: ReadonlyArray<Standing>;
}

// A table of players who each put an ante in the pot and go to a showdown every round.
export class Table {
  readonly names: ReadonlyArray<string>;
  private readonly stacks = new Map<string, number>();

  constructor(names: ReadonlyArray<string>, buyIn: number) {
    this.names = [...names];
    for (const name of names) {
      this.stacks.set(name, buyIn);
    }
  }

  stackOf(name: string): number {
    return this.stacks.get(name) ?? 0;
  }

  get totalChips(): number {
    let total = 0;
    for (const stack of this.stacks.values()) {
      total += stack;
    }
    return total;
  }

  // Deals one card to each player, twice round the table, then burns a card before the flop, the turn
  // and the river, as a dealer does.
  play(deck: Deck, ante: number): Round {
    const holes: Card[][] = this.names.map(() => []);
    for (let pass = 0; pass < 2; pass++) {
      for (const hole of holes) {
        hole.push(...deck.deal(1));
      }
    }
    const board: Card[] = [];
    for (const street of [3, 1, 1]) {
      deck.deal(1);
      board.push(...deck.deal(street));
    }
    let pot = 0;
    for (const name of this.names) {
      const paid = Math.min(ante, this.stackOf(name));
      this.stacks.set(name, this.stackOf(name) - paid);
      pot += paid;
    }
    const seats = this.names.map((name, index): Seat => ({ name, hole: holes[index] }));
    const standings = showdown(board, seats, pot);
    for (const standing of standings) {
      this.stacks.set(standing.seat.name, this.stackOf(standing.seat.name) + standing.won);
    }
    return { board, standings };
  }
}
