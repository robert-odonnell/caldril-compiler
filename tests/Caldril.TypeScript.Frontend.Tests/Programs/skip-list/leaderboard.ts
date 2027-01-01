import type { LevelSource } from "./levels.ts";
import { SkipListMap } from "./skiplist.ts";
import type { Comparator } from "./skiplist.ts";

/** A sorted set: the keys of a skip list, with positions. */
export class OrderedSet<T> {
  private readonly items: SkipListMap<T, boolean>;

  constructor(compare: Comparator<T>, levels: LevelSource) {
    this.items = new SkipListMap<T, boolean>(compare, levels);
  }

  get size(): number {
    return this.items.size;
  }

  add(item: T): boolean {
    return this.items.set(item, true);
  }

  delete(item: T): boolean {
    return this.items.delete(item);
  }

  has(item: T): boolean {
    return this.items.has(item);
  }

  /** How many members sort before `item`, which need not be a member. */
  rank(item: T): number {
    return this.items.rank(item);
  }

  at(index: number): T {
    return this.items.select(index).key;
  }

  /** The members from position `start` up to, not including, `end`, both clamped to the set. */
  slice(start: number, end: number): T[] {
    const members: T[] = [];
    for (let index = Math.max(start, 0); index < Math.min(end, this.size); index++) {
      members.push(this.at(index));
    }
    return members;
  }

  toArray(): T[] {
    return this.items.keys();
  }
}

export interface Standing {
  readonly name: string;
  readonly score: number;
}

export class UnknownPlayerError extends Error {
  readonly player: string;

  constructor(player: string) {
    super(`${player} has no score`);
    this.name = "UnknownPlayerError";
    this.player = player;
  }
}

/** Highest score first; equal scores in name order, so every player has one definite place. */
function byScoreThenName(a: Standing, b: Standing): number {
  if (a.score !== b.score) {
    return b.score - a.score;
  }
  return a.name < b.name ? -1 : a.name > b.name ? 1 : 0;
}

export class Leaderboard {
  private readonly scores = new Map<string, number>();
  private readonly order: OrderedSet<Standing>;

  constructor(levels: LevelSource) {
    this.order = new OrderedSet<Standing>(byScoreThenName, levels);
  }

  /** Records a player's score, replacing an earlier one, and returns the player's new place. */
  submit(name: string, score: number): number {
    const previous = this.scores.get(name);
    if (previous !== undefined) {
      this.order.delete({ name, score: previous });
    }
    this.scores.set(name, score);
    this.order.add({ name, score });
    return this.placeOf(name);
  }

  /** Places count from 1. */
  placeOf(name: string): number {
    const score = this.scores.get(name);
    if (score === undefined) {
      throw new UnknownPlayerError(name);
    }
    return this.order.rank({ name, score }) + 1;
  }

  top(count: number): Standing[] {
    return this.order.slice(0, count);
  }

  /** The player with `radius` neighbours on each side, where there are that many. */
  around(name: string, radius: number): Standing[] {
    const place = this.placeOf(name);
    return this.order.slice(place - 1 - radius, place + radius);
  }

  /** How many players scored strictly more: the empty name sorts before every real one. */
  countAbove(score: number): number {
    return this.order.rank({ name: "", score });
  }
}
