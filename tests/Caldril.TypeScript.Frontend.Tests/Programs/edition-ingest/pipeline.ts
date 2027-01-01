import type { Request, Manuscript, Edition } from "./model.ts";

type StageValue = Request | Manuscript | Edition;
export type Stage<In, Out> = (input: In) => Promise<Out>;

export class Pipeline<In, Out extends StageValue> {
  private readonly run: Stage<In, Out>;
  readonly stageNames: string[];

  private constructor(run: Stage<In, Out>, stageNames: string[]) {
    this.run = run;
    this.stageNames = stageNames;
  }

  static start<T extends StageValue>(): Pipeline<T, T> {
    return new Pipeline<T, T>(async (input: T) => input, []);
  }

  then<Next extends StageValue>(name: string, stage: Stage<Out, Next>): Pipeline<In, Next> {
    const previous = this.run;
    return new Pipeline<In, Next>(
      async (input: In) => {
        const intermediate = await previous(input);
        return await stage(intermediate);
      },
      [...this.stageNames, name],
    );
  }

  async execute(input: In): Promise<Out> {
    return await this.run(input);
  }
}

export async function retry<T extends StageValue>(
  attempts: number,
  action: (attempt: number) => Promise<T>,
): Promise<T> {
  let lastError: unknown = null;
  for (let attempt = 1; attempt <= attempts; attempt++) {
    try {
      return await action(attempt);
    } catch (e) {
      lastError = e;
    }
  }
  throw lastError instanceof Error ? lastError : new Error("retry failed");
}
