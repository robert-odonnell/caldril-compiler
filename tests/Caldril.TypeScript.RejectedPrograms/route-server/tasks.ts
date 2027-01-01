export type Status = "open" | "done";

export interface Task {
  readonly id: number;
  readonly title: string;
  readonly status: Status;
  readonly tags: readonly string[];
}

export class TaskStore {
  private readonly tasks = new Map<number, Task>();
  private nextId = 1;

  add(title: string, ...tags: string[]): Task {
    const task: Task = { id: this.nextId++, title, status: "open", tags };
    this.tasks.set(task.id, task);
    return task;
  }

  find(id: number): Task | undefined {
    return this.tasks.get(id);
  }

  update(id: number, change: Partial<Omit<Task, "id">>): Task | undefined {
    const task = this.tasks.get(id);
    if (!task) return undefined;
    const next = { ...task, ...change };
    this.tasks.set(id, next);
    return next;
  }

  remove = (id: number) => this.tasks.delete(id);

  *list(filter: { status?: Status; tag?: string } = {}): Generator<Task> {
    for (const task of this.tasks.values()) {
      if (filter.status && task.status !== filter.status) continue;
      if (filter.tag && !task.tags.includes(filter.tag)) continue;
      yield task;
    }
  }
}
