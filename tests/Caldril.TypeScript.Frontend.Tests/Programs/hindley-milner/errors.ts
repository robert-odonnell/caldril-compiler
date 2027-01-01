/** Everything the checker rejects, in the text or in its types. */
export class MlError extends Error {
  constructor(name: string, message: string) {
    super(message);
    this.name = name;
  }
}

export class ParseError extends MlError {
  readonly column: number;

  constructor(message: string, column: number) {
    super("ParseError", `${message} at column ${column}`);
    this.column = column;
  }
}

export class UnboundVariableError extends MlError {
  readonly variable: string;

  constructor(variable: string, column: number) {
    super("UnboundVariableError", `'${variable}' at column ${column} is not bound`);
    this.variable = variable;
  }
}

/** Two types that had to be equal are not. */
export class MismatchError extends MlError {
  readonly expected: string;
  readonly found: string;

  constructor(context: string, expected: string, found: string) {
    super("MismatchError", `${context}: expected ${expected}, found ${found}`);
    this.expected = expected;
    this.found = found;
  }
}

/** The occurs check failed: a variable would have to contain itself. */
export class InfiniteTypeError extends MlError {
  constructor(context: string, variable: string, type: string) {
    super("InfiniteTypeError", `${context}: ${variable} would have to equal ${type}`);
  }
}
