export interface Problem { readonly name: string; readonly message: string }
export interface RetryPolicy {
  readonly attempts: number;
  readonly delay: number;
  readonly factor?: number;
  readonly retryIf?: (error: Problem) => boolean;
}

export type Outcome<T> = { ok: true; value: T; attempts: number } | { ok: false; error: Problem; attempts: number };

export const sleep = (ms: number): Promise<void> => new Promise(resolve => setTimeout(resolve, ms));

export async function retry<T>(run: (attempt: number) => Promise<T>, { attempts, delay, factor = 2, retryIf = () => true }: RetryPolicy): Promise<Outcome<T>> {
  let wait = delay;
  for (let attempt = 1; ; attempt++) {
    try {
      return { ok: true, value: await run(attempt), attempts: attempt };
    } catch (thrown) {
      const error = thrown instanceof Error ? thrown : new Error(String(thrown));
      if (attempt >= attempts || !retryIf(error)) return { ok: false, error, attempts: attempt };
      await sleep(wait);
      wait *= factor;
    }
  }
}
