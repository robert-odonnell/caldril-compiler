import { err, ok, type Result } from "./result.ts";

export type Rule<T> = (value: T) => string | null;

export function required(label: string): Rule<string> {
  return (value) => (value.trim().length === 0 ? `${label} is required` : null);
}

export function minLength(label: string, min: number): Rule<string> {
  return (value) => (value.length < min ? `${label} must be at least ${min} characters` : null);
}

export function maxLength(label: string, max: number): Rule<string> {
  return (value) => (value.length > max ? `${label} must be at most ${max} characters` : null);
}

export function matches(label: string, test: (ch: string) => boolean, description: string): Rule<string> {
  return (value) => {
    for (const ch of value) {
      if (!test(ch)) {
        return `${label} may only contain ${description} ('${ch}' found)`;
      }
    }
    return null;
  };
}

export function between(label: string, low: number, high: number): Rule<number> {
  return (value) => (value < low || value > high ? `${label} must be between ${low} and ${high}` : null);
}

export function check<T>(value: T, rules: Rule<T>[]): Result<T, string[]> {
  const problems: string[] = [];
  for (const rule of rules) {
    const problem = rule(value);
    if (problem !== null) {
      problems.push(problem);
    }
  }
  return problems.length === 0 ? ok(value) : err(problems);
}

export function isEmail(text: string): boolean {
  const at = text.indexOf("@");
  if (at <= 0 || at !== text.lastIndexOf("@")) {
    return false;
  }
  const domain = text.slice(at + 1);
  const dot = domain.lastIndexOf(".");
  return dot > 0 && dot < domain.length - 2 && !domain.includes(" ");
}

export function parseAge(text: string): Result<number> {
  const age = Number(text);
  if (text.trim() === "" || !Number.isInteger(age)) {
    return err(`'${text}' is not a whole number`);
  }
  return ok(age);
}
