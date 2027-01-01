// The file system's errors: each has an errno-style code and the path it is about.
export class FsError extends Error {
  readonly code: string;
  readonly path: string;

  constructor(code: string, path: string, message: string) {
    super(message);
    this.name = "FsError";
    this.code = code;
    this.path = path;
  }
}

export class NotFoundError extends FsError {
  constructor(path: string) {
    super("ENOENT", path, `no such file or directory: ${path}`);
    this.name = "NotFoundError";
  }
}

export class NotADirectoryError extends FsError {
  constructor(path: string) {
    super("ENOTDIR", path, `not a directory: ${path}`);
    this.name = "NotADirectoryError";
  }
}

export class IsADirectoryError extends FsError {
  constructor(path: string) {
    super("EISDIR", path, `is a directory: ${path}`);
    this.name = "IsADirectoryError";
  }
}

export class ExistsError extends FsError {
  constructor(path: string) {
    super("EEXIST", path, `already exists: ${path}`);
    this.name = "ExistsError";
  }
}

export class PermissionDeniedError extends FsError {
  readonly user: string;
  readonly access: string;

  constructor(path: string, user: string, access: string) {
    super("EACCES", path, `${user} may not ${access} ${path}`);
    this.name = "PermissionDeniedError";
    this.user = user;
    this.access = access;
  }
}

export class QuotaExceededError extends FsError {
  readonly needed: number;
  readonly free: number;

  constructor(path: string, needed: number, free: number) {
    super("EDQUOT", path, `${path} needs ${needed} bytes, ${free} are free`);
    this.name = "QuotaExceededError";
    this.needed = needed;
    this.free = free;
  }
}

export class TooManyLinksError extends FsError {
  constructor(path: string, limit: number) {
    super("ELOOP", path, `more than ${limit} symbolic links while resolving ${path}`);
    this.name = "TooManyLinksError";
  }
}

// A command the shell cannot run as written.
export class UsageError extends Error {
  constructor(command: string, message: string) {
    super(`${command}: ${message}`);
    this.name = "UsageError";
  }
}
