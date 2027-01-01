/** Every failure the interpreter reports derives from LispError. */
export class LispError extends Error {
  constructor(name: string, message: string) {
    super(message);
    this.name = name;
  }
}

/** The text could not be read as S-expressions. */
export class ReadError extends LispError {
  readonly line: number;
  readonly column: number;

  constructor(message: string, line: number, column: number) {
    super("ReadError", message);
    this.line = line;
    this.column = column;
  }
}

/** The forms were read, but evaluating them failed. */
export class EvaluationError extends LispError {}

export class UnboundSymbolError extends EvaluationError {
  constructor(symbol: string) {
    super("UnboundSymbolError", `'${symbol}' is not defined`);
  }
}

export class TypeMismatchError extends EvaluationError {
  constructor(operation: string, expected: string, actual: string) {
    super("TypeMismatchError", `${operation}: expected ${expected}, got ${actual}`);
  }
}

export class ArityError extends EvaluationError {
  constructor(callee: string, expected: string, received: number) {
    super("ArityError", `${callee} takes ${expected}, got ${received}`);
  }
}

export class MalformedFormError extends EvaluationError {
  constructor(form: string, detail: string) {
    super("MalformedFormError", `${form}: ${detail}`);
  }
}

export class DivisionByZeroError extends EvaluationError {
  constructor(operation: string) {
    super("DivisionByZeroError", `${operation}: division by zero`);
  }
}

/** Raised by the program itself through (error "message" irritant ...). */
export class UserError extends EvaluationError {
  constructor(message: string, irritants: readonly string[]) {
    super("UserError", irritants.length === 0 ? message : `${message}: ${irritants.join(" ")}`);
  }
}
