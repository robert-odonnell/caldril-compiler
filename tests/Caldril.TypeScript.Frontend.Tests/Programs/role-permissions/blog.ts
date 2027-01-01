import { Permissions } from "Access/permissions.ts";
import { Policy } from "./policy.ts";

export interface User {
  readonly name: string;
  readonly roles: readonly ("reader" | "author" | "editor" | "admin")[];
  readonly suspended?: boolean;
}

export interface Article {
  readonly title: string;
  readonly author: string;
  readonly state: "draft" | "published" | "archived";
}

export interface Comment {
  readonly by: string;
  readonly text: string;
}

export type Blog = {
  article: { actions: "read" | "write" | "publish" | "delete"; resource: Article };
  comment: { actions: "read" | "write" | "hide"; resource: Comment };
};

export const policy = new Policy<User, Blog>();

const conditions = new Permissions<User, { article: Article; comment: Comment }>();
const published = (_: User, article: Article) => article.state === "published";
const suspended = (user: User, _: Comment) => user.suspended ?? false;
const authorOwns = (user: User, article: Article) => article.author === user.name;

const reader = policy
  .role("reader")
  .can("article", ["read"], (user, article) => conditions.matches("article", article, user, published))
  .can("comment", ["read", "write"])
  .cannot("comment", ["write"], "you are suspended", (user, comment) => conditions.matches("comment", comment, user, suspended));

const author = policy
  .role("author")
  .inherits([reader])
  .can("article", ["read", "write", "delete"], (user, article) => conditions.matches("article", article, user, authorOwns))
  .cannot("article", ["delete"], "published articles stay", (user, article) => conditions.matches("article", article, user, published));

const editor = policy.role("editor").inherits([author]).can("article", ["read", "write", "publish"]).can("comment", ["hide"]);

policy.role("admin").inherits([editor]).can("article", "*").can("comment", "*");
