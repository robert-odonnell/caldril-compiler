import { HttpError, type Router } from "./routing/router.ts";

type Status = "open" | "done";
interface Task {
  id: string;
  list: string;
  title: string;
  status: Status;
  tags?: string[];
}

type NewTask = Pick<Task, "title"> & Partial<Pick<Task, "tags">>;

function readNewTask(body: unknown): NewTask {
  if (typeof body !== "object" || body === null) throw new HttpError(400, "A body is needed");
  const title = "title" in body ? body.title : undefined;
  const tags = "tags" in body ? body.tags : undefined;
  if (typeof title !== "string" || title.trim() === "") throw new HttpError(422, "Invalid task", { errors: [{ field: "title", message: "is empty" }] });
  return Array.isArray(tags) ? { title, tags: tags.map(String) } : { title };
}

export function registerTasks(router: Router) {
  const tasks = new Map<string, Task>();
  let counter = 0;

  function find(list: string, id: string): Task {
    const task = tasks.get(id);
    if (task?.list !== list) throw new HttpError(404, "No such task", { list, id });
    return task;
  }

  router.route("/lists/:list/tasks", {
    GET: async ({ params: { list } }) => [...tasks.values()].filter(task => task.list === list),
    POST: async ({ params, body }) => {
      const task: Task = { id: `t${++counter}`, list: params.list, status: "open", ...readNewTask(body) };
      tasks.set(task.id, task);
      return task;
    },
  });

  return router.route("/lists/:list/tasks/:id", {
    GET: async ({ params }) => find(params.list, params.id),
    PUT: async ({ params, body }) => {
      const task = find(params.list, params.id);
      if (typeof body !== "object" || body === null) throw new HttpError(400, "A body is needed");
      if ("title" in body && typeof body.title === "string") task.title = body.title;
      if ("status" in body && (body.status === "open" || body.status === "done")) task.status = body.status;
      return task;
    },
    DELETE: async ({ params: { list, id } }) => {
      find(list, id);
      tasks.delete(id);
      return undefined;
    },
  });
}
