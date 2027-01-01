import { SchemaError } from "./database.ts";
import type { Row } from "./database.ts";
import type { Migration } from "./migration.ts";

function text(row: Row, column: string): string {
  const cell = row.get(column);
  return typeof cell === "string" ? cell : "";
}

function integer(row: Row, column: string): number {
  const cell = row.get(column);
  return typeof cell === "number" ? cell : 0;
}

// A migration that changes nothing and cannot be undone: a stand-in for catalogs that are only checked.
export function marker(version: number, name: string, description: string, requires?: readonly number[]): Migration {
  return { version, name, description, requires, async up() {} };
}

// The project's migrations, in the order their files happened to be registered.
export function catalog(): Migration[] {
  return [
    {
      version: 3,
      name: "orders-status",
      description: "add orders.status: void for an order of nothing, open for the rest",
      requires: [2],
      async up(db) {
        await db.addColumn("orders", { name: "status", type: "text", fallback: "open" });
        await db.update("orders", "status", (row) => (integer(row, "total_cents") === 0 ? "void" : "open"));
      },
      down: (db) => db.dropColumn("orders", "status"),
    },
    {
      version: 1,
      name: "create-users",
      description: "create users with an email and a name",
      async up(db) {
        await db.createTable("users", [
          { name: "email", type: "text", fallback: "" },
          { name: "name", type: "text", fallback: "" },
        ]);
      },
      down: (db) => db.dropTable("users"),
    },
    {
      version: 2,
      name: "create-orders",
      description: "create orders with the customer's email and a total in cents",
      requires: [1],
      async up(db) {
        await db.createTable("orders", [
          { name: "customer", type: "text", fallback: "" },
          { name: "total_cents", type: "integer", fallback: 0 },
        ]);
      },
      down: (db) => db.dropTable("orders"),
    },
    {
      version: 5,
      name: "users-email-key",
      description: "add users.email_key, the email in lower case, which no two users may share",
      requires: [1],
      async up(db) {
        await db.addColumn("users", { name: "email_key", type: "text", fallback: "" });
        await db.update("users", "email_key", (row) => text(row, "email").toLowerCase());
        const seen = new Set<string>();
        for (const row of db.find("users")?.rows() ?? []) {
          const key = text(row, "email_key");
          if (seen.has(key)) throw new SchemaError("users", `two users share the email key '${key}'`);
          seen.add(key);
        }
      },
      down: (db) => db.dropColumn("users", "email_key"),
    },
    {
      version: 4,
      name: "users-display-name",
      description: "rename users.name to display_name",
      requires: [1],
      up: (db) => db.renameColumn("users", "name", "display_name"),
      down: (db) => db.renameColumn("users", "display_name", "name"),
    },
    {
      // No down: once the cents are dropped the old column cannot be rebuilt exactly.
      version: 6,
      name: "orders-total-text",
      description: "replace orders.total_cents by total, a decimal text",
      requires: [2, 3],
      async up(db) {
        await db.addColumn("orders", { name: "total", type: "text", fallback: "0.00" });
        await db.update("orders", "total", (row) => {
          const cents = integer(row, "total_cents");
          return `${Math.floor(cents / 100)}.${String(cents % 100).padStart(2, "0")}`;
        });
        await db.dropColumn("orders", "total_cents");
      },
    },
  ];
}
