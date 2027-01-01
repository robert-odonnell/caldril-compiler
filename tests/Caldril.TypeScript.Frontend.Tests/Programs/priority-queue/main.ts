import { PriorityQueue } from "./heap.ts";

const numbers = new PriorityQueue<number>((a, b) => a - b);
numbers.push(42, 7, 19, 3, 25, 3, 88, 1);
console.log(`size ${numbers.size}, smallest ${numbers.peek()}`);
console.log(`ascending: ${numbers.drain().join(" ")}`);
console.log(`empty pop: ${numbers.pop()}`);

const maxHeap = new PriorityQueue<number>((a, b) => b - a);
maxHeap.push(...[5, 1, 9, 3, 7]);
console.log(`descending: ${maxHeap.drain().join(" ")}`);

type Priority = "critical" | "high" | "normal" | "low";
const RANK: Record<Priority, number> = { critical: 0, high: 1, normal: 2, low: 3 };

interface Task {
  id: number;
  title: string;
  priority: Priority;
}

let nextId = 1;
function task(title: string, priority: Priority): Task {
  return { id: nextId++, title, priority };
}

const tasks = new PriorityQueue<Task>((a, b) => {
  const byRank = RANK[a.priority] - RANK[b.priority];
  return byRank !== 0 ? byRank : a.id - b.id;
});
tasks.push(
  task("write report", "normal"),
  task("fix outage", "critical"),
  task("reply to email", "low"),
  task("review pull request", "high"),
  task("plan sprint", "normal"),
  task("rotate keys", "critical"),
);
console.log("work order:");
while (!tasks.isEmpty()) {
  const next = tasks.pop()!;
  console.log(`  #${next.id} [${next.priority}] ${next.title}`);
}

function kSmallest(values: number[], k: number): number[] {
  const heap = new PriorityQueue<number>((a, b) => b - a);
  for (const value of values) {
    heap.push(value);
    if (heap.size > k) {
      heap.pop();
    }
  }
  return heap.drain().reverse();
}
console.log(`three smallest: ${kSmallest([9, 4, 7, 1, 8, 2, 6, 3, 5], 3).join(", ")}`);

function mergeSorted(lists: number[][]): number[] {
  interface Cursor {
    list: number;
    index: number;
  }
  const heap = new PriorityQueue<Cursor>((a, b) => lists[a.list][a.index] - lists[b.list][b.index]);
  lists.forEach((list, i) => {
    if (list.length > 0) {
      heap.push({ list: i, index: 0 });
    }
  });
  const merged: number[] = [];
  let cursor = heap.pop();
  while (cursor !== undefined) {
    merged.push(lists[cursor.list][cursor.index]);
    if (cursor.index + 1 < lists[cursor.list].length) {
      heap.push({ list: cursor.list, index: cursor.index + 1 });
    }
    cursor = heap.pop();
  }
  return merged;
}
console.log(`merged: ${mergeSorted([[1, 4, 9], [2, 3, 10, 11], [], [0, 5]]).join(" ")}`);

class RunningMedian {
  private readonly lower = new PriorityQueue<number>((a, b) => b - a);
  private readonly upper = new PriorityQueue<number>((a, b) => a - b);

  add(value: number): void {
    if (this.lower.isEmpty() || value <= this.lower.peek()!) {
      this.lower.push(value);
    } else {
      this.upper.push(value);
    }
    if (this.lower.size > this.upper.size + 1) {
      this.upper.push(this.lower.pop()!);
    } else if (this.upper.size > this.lower.size) {
      this.lower.push(this.upper.pop()!);
    }
  }

  median(): number {
    if (this.lower.size === this.upper.size) {
      return (this.lower.peek()! + this.upper.peek()!) / 2;
    }
    return this.lower.peek()!;
  }
}

const running = new RunningMedian();
const medians: number[] = [];
for (const value of [5, 15, 1, 3, 8, 7, 9, 10, 20, 2]) {
  running.add(value);
  medians.push(running.median());
}
console.log(`running medians: ${medians.join(" ")}`);
