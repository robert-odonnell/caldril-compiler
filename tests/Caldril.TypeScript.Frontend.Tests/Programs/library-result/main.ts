import {
  all, andThen, attempt, both, err, fromPromise, isErr, map, mapErr, match, none, ok, Option, orElse, partition, some, unwrap,
  UnwrapError, unwrapOr, type Result,
} from "./result";

type ParseError =
  | { kind: "empty" }
  | { kind: "not-a-number"; text: string }
  | { kind: "out-of-range"; value: number; min: number; max: number };

function parse(text: string): Result<number, ParseError> {
  if (text.trim() === "") return err({ kind: "empty" });
  const value = Number(text);
  return Number.isNaN(value) ? err({ kind: "not-a-number", text }) : ok(value);
}

const within = (min: number, max: number) => (value: number): Result<number, ParseError> =>
  value < min || value > max ? err({ kind: "out-of-range", value, min, max }) : ok(value);

function describe(error: ParseError): string {
  switch (error.kind) {
    case "empty": return "nothing was given";
    case "not-a-number": return `"${error.text}" is not a number`;
    case "out-of-range": return `${error.value} is not between ${error.min} and ${error.max}`;
  }
}

for (const text of ["42", "", "forty", "420"]) {
  const percent = andThen(parse(text), within(0, 100));
  const line = match(map(percent, (n) => n / 100), {
    ok: (share) => `share ${share}`,
    err: describe,
  });
  console.log(JSON.stringify(text), "->", line, "/", unwrapOr(percent, -1));
}

interface User { id: number; name: string; email?: string }
const users = new Map<number, User>([
  [1, { id: 1, name: "Ada", email: "ada@example.org" }],
  [2, { id: 2, name: "Bob" }],
]);

const emailOf = (id: number) => Option.andThen(Option.from(users.get(id)), (user) => Option.from(user.email));
for (const id of [1, 2, 3]) {
  const domain = Option.map(emailOf(id), (email) => email.split("@")[1]!);
  console.log(id, Option.unwrapOr(domain, "no domain"), Option.okOr(domain, `user ${id}`).ok);
}
console.log([...Option.values([some(1), none, some(3)])].join(), Option.filter(some(4), (n) => n % 2 === 1).some);

const joined = both(parse("1"), map(parse("2"), (n) => "two".repeat(n)));
if (joined.ok) {
  const [n, s] = joined.value;
  console.log(n + 1, s.toUpperCase(), joined.value.length);
}
const sum = map(all(["1", "2", "3"].map(parse)), (values) => values.reduce((a, b) => a + b, 0));
console.log(unwrap(sum));
const failed = all([parse("1"), parse("x"), parse("")]);
if (isErr(failed)) console.log("first error:", describe(failed.error));

const [numbers, errors] = partition(["3", "4", "", "?", "5"].map(parse));
console.log(numbers.reduce((a, b) => a + b, 0), errors.map((e) => e.kind).join());

const portOf = (text: string): Result<number> => attempt(() => {
  const config: unknown = JSON.parse(text);
  if (typeof config !== "object" || config === null || Array.isArray(config) || !("port" in config) || typeof config.port !== "number") throw new Error("no port");
  return config.port;
});
const port = portOf('{"port": 80');
console.log(port.ok, unwrapOr(port, 8080), unwrapOr(portOf('{"port": 81}'), 0), portOf("[80]").ok);
const recovered = orElse(mapErr(port, () => "bad json"), (why) => (why === "bad json" ? ok(1) : err(why)));
console.log(unwrap(recovered));

try {
  unwrap(parse("nope"));
} catch (error) {
  if (error instanceof UnwrapError) console.log(error.name, error.message);
}

const fetchName = async (id: number): Promise<string> => {
  await Promise.resolve();
  const user = users.get(id);
  if (!user) throw new Error(`no user ${id}`);
  return user.name;
};
const results = await Promise.all([1, 9].map((id) => fromPromise(fetchName(id))));
for (const result of results) console.log(result.ok ? result.value : result.error.message);
