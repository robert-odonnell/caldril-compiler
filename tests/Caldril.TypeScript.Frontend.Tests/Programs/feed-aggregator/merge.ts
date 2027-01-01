import type { FeedItem } from "./types.ts";

// A binary heap ordered by `before`: pop gives an item that no other item comes before.
export class MinHeap<T> {
  private readonly items: T[] = [];
  private readonly before: (a: T, b: T) => boolean;

  constructor(before: (a: T, b: T) => boolean) {
    this.before = before;
  }

  push(item: T): void {
    this.items.push(item);
    let child = this.items.length - 1;
    while (child > 0) {
      const parent = (child - 1) >> 1;
      if (!this.before(this.items[child], this.items[parent])) {
        break;
      }
      this.swap(child, parent);
      child = parent;
    }
  }

  pop(): T | undefined {
    if (this.items.length === 0) {
      return undefined;
    }
    const top = this.items[0];
    const last = this.items.pop();
    if (last !== undefined && this.items.length > 0) {
      this.items[0] = last;
      this.sink(0);
    }
    return top;
  }

  private sink(start: number): void {
    let parent = start;
    for (;;) {
      const left = 2 * parent + 1;
      const right = left + 1;
      let least = parent;
      if (left < this.items.length && this.before(this.items[left], this.items[least])) {
        least = left;
      }
      if (right < this.items.length && this.before(this.items[right], this.items[least])) {
        least = right;
      }
      if (least === parent) {
        return;
      }
      this.swap(parent, least);
      parent = least;
    }
  }

  private swap(a: number, b: number): void {
    const held = this.items[a];
    this.items[a] = this.items[b];
    this.items[b] = held;
  }
}

export function inTimeOrder(items: readonly FeedItem[]): boolean {
  return items.every((item, index) => index === 0 || items[index - 1].timestamp <= item.timestamp);
}

interface Head {
  readonly feed: number;
  readonly index: number;
  readonly item: FeedItem;
}

// Merges feeds that are each in time order. Equal timestamps keep the order of the feeds.
export function mergeByTime(feeds: readonly (readonly FeedItem[])[]): FeedItem[] {
  const heap = new MinHeap<Head>((a, b) =>
    a.item.timestamp !== b.item.timestamp ? a.item.timestamp < b.item.timestamp : a.feed < b.feed,
  );
  feeds.forEach((feed, index) => {
    if (feed.length > 0) {
      heap.push({ feed: index, index: 0, item: feed[0] });
    }
  });
  const merged: FeedItem[] = [];
  for (let head = heap.pop(); head !== undefined; head = heap.pop()) {
    merged.push(head.item);
    const feed = feeds[head.feed];
    const next = head.index + 1;
    if (next < feed.length) {
      heap.push({ feed: head.feed, index: next, item: feed[next] });
    }
  }
  return merged;
}

export interface Deduplicated {
  readonly unique: FeedItem[];
  // The later copies that were dropped, in merged order.
  readonly dropped: FeedItem[];
}

// Keeps the first item of each id. After a merge by time that is the earliest copy.
export function dedupe(items: readonly FeedItem[]): Deduplicated {
  const seen = new Set<string>();
  const unique: FeedItem[] = [];
  const dropped: FeedItem[] = [];
  for (const item of items) {
    if (seen.has(item.id)) {
      dropped.push(item);
    } else {
      seen.add(item.id);
      unique.push(item);
    }
  }
  return { unique, dropped };
}

// Tags by how many items carry them, most used first, ties by name.
export function tagCounts(items: readonly FeedItem[]): [string, number][] {
  const counts = new Map<string, number>();
  for (const item of items) {
    for (const tag of item.tags) {
      counts.set(tag, (counts.get(tag) ?? 0) + 1);
    }
  }
  return [...counts].sort((a, b) => (a[1] !== b[1] ? b[1] - a[1] : a[0] < b[0] ? -1 : 1));
}

export function countBySource(items: readonly FeedItem[]): Map<string, number> {
  const counts = new Map<string, number>();
  for (const item of items) {
    counts.set(item.source, (counts.get(item.source) ?? 0) + 1);
  }
  return counts;
}

// An order-sensitive fingerprint of a timeline: FNV-1a over ids and timestamps.
export function digest(items: readonly FeedItem[]): string {
  let hash = 0x811c9dc5;
  for (const item of items) {
    for (const ch of `${item.id}@${item.timestamp};`) {
      hash = Math.imul(hash ^ (ch.codePointAt(0) ?? 0), 0x01000193) >>> 0;
    }
  }
  return hash.toString(16).padStart(8, "0");
}
