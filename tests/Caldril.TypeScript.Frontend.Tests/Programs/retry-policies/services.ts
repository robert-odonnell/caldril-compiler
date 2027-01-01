import { NotFoundError, RateLimitError, ServiceError, TimeoutError, TransientError, ValidationError } from "./errors.ts";

type Step = "ok" | "timeout" | "busy" | "limit" | "invalid" | "missing" | "crash";

// A service whose behaviour is scripted call by call; after the script it succeeds.
export class ScriptedService {
  readonly name: string;
  private readonly script: readonly Step[];
  calls = 0;

  constructor(name: string, script: readonly Step[]) {
    this.name = name;
    this.script = script;
  }

  async fetch(key: string): Promise<string> {
    const step = this.script.at(this.calls) ?? "ok";
    this.calls++;
    switch (step) {
      case "ok":
        return this.name + ":" + key + "#" + String(this.calls);
      case "timeout":
        throw new TimeoutError(this.name, 3000);
      case "busy":
        throw new TransientError(this.name, "connection reset");
      case "limit":
        throw new RateLimitError(this.name, 900);
      case "invalid":
        throw new ValidationError(this.name, "key", "'" + key + "' is malformed");
      case "missing":
        throw new NotFoundError(this.name, key);
      case "crash":
        throw new RangeError("index out of range in " + this.name);
    }
  }
}

export function classify(error: unknown): string {
  if (error instanceof RateLimitError) {
    return "rate-limit(" + String(error.retryAfter) + ")";
  }
  if (error instanceof TimeoutError) {
    return "timeout(" + String(error.after) + ")";
  }
  if (error instanceof TransientError) {
    return "transient";
  }
  if (error instanceof ValidationError) {
    return "validation(" + error.field + ")";
  }
  if (error instanceof ServiceError) {
    return "service";
  }
  if (error instanceof Error) {
    return "other(" + error.name + ")";
  }
  return "not an error";
}
