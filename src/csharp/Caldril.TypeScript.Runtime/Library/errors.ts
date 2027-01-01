// The payload of the TypeScript error code. The VM dispatches toString on the actual class.
interface ErrorOptions { cause?: unknown; }
interface ErrorText { toString(): string; }

interface ErrorMessage { message: string; }
interface ErrorName { name: string; }
interface ErrorFields extends ErrorName, ErrorMessage {}
interface ErrorMessageText extends ErrorMessage, ErrorText {}
interface ErrorNameText extends ErrorName, ErrorText {}
interface ErrorView extends ErrorFields, ErrorText {}

// What `e as { readonly message?: string }` and `"message" in e` read an error as. A view is
// listed by its class, so each choice of the members has one.
interface ErrorMaybeMessage { readonly message?: string; }
interface ErrorMaybeName { readonly name?: string; }
interface ErrorMaybeFields extends ErrorMaybeMessage, ErrorMaybeName {}
interface ErrorMaybeMessageCause extends ErrorMaybeMessage, ErrorOptions {}
interface ErrorMaybeNameCause extends ErrorMaybeName, ErrorOptions {}
interface ErrorMaybeAll extends ErrorMaybeFields, ErrorOptions {}

export class Error implements ErrorOptions, ErrorText, ErrorMessage, ErrorName, ErrorFields, ErrorMessageText, ErrorNameText, ErrorView,
    ErrorMaybeMessage, ErrorMaybeName, ErrorMaybeFields, ErrorMaybeMessageCause, ErrorMaybeNameCause, ErrorMaybeAll {
    message: string;
    name: string;
    cause?: unknown;

    constructor(message?: string, options?: ErrorOptions) {
        this.message = message ?? "";
        this.name = "Error";
        if (options !== undefined && "cause" in options) this.cause = options.cause;
    }

    toString(): string {
        if (this.name === "") return this.message;
        if (this.message === "") return this.name;
        return this.name + ": " + this.message;
    }
}

export class RangeError extends Error {
    constructor(message?: string, options?: ErrorOptions) {
        super(message, options);
        this.name = "RangeError";
    }
}

export class TypeError extends Error {
    constructor(message?: string, options?: ErrorOptions) {
        super(message, options);
        this.name = "TypeError";
    }
}

// 03-profile.md §2. Each failing disposer wraps the pending thrown object.
export class SuppressedError extends Error {
    error: unknown;
    suppressed: unknown;
    constructor(error: unknown, suppressed: unknown, message?: string) {
        super(message);
        this.name = "SuppressedError";
        this.error = error;
        this.suppressed = suppressed;
    }
}

// 03-profile.md section 6, Tasks and utility types. Each aggregate owns its errors array.
export class AggregateError extends Error {
    errors: unknown[];
    constructor(errors: readonly unknown[], message?: string, options?: ErrorOptions) {
        super(message, options);
        this.name = "AggregateError";
        this.errors = errors.slice();
    }
}

export class SyntaxError extends Error {
    constructor(message?: string, options?: ErrorOptions) {
        super(message, options);
        this.name = "SyntaxError";
    }
}

export class URIError extends Error {
    constructor(message?: string, options?: ErrorOptions) {
        super(message, options);
        this.name = "URIError";
    }
}

// The array, word and UTF-8 operations still emitted in IR use the same throws.
export function failRange(message: string): never {
    throw new RangeError(message);
}

export function failType(message: string): never {
    throw new TypeError(message);
}

// A catch unwraps this private carrier when a program throws an object outside Error's hierarchy.
export class ThrownObject extends Error {
    value: unknown;
}
