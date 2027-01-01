import { key } from "Injection/key.ts";
import type { AuditLog, Clock, Database, Mailer, OrderService, UserSession } from "./services.ts";

export const Keys = {
  clock: key<Clock>("clock"),
  database: key<Database>("database"),
  session: key<UserSession>("session"),
  audit: key<AuditLog>("audit"),
  orders: key<OrderService>("orders"),
  mailer: key<Mailer>("mailer"),
  requestId: key<string>("requestId"),
} as const;
