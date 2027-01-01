import { formatIssue, SchemaError, type Infer, type SafeResult } from "Schema/core.ts";
import { array, boolean, literal, number, object, string } from "Schema/types.ts";

const Address = object({
  street: string().min(3),
  zip: string().matches(/^\d{5}$/, "a zip code"),
});

const Person = object({
  name: string().min(1),
  age: number().between(0, 150).optional(),
  role: literal("admin", "member"),
  address: Address,
  tags: array(string()).default([]),
});

const Signup = Person.extend({
  email: string().matches(/^[^@\s]+@[^@\s]+$/, "an address").transform(value => value.toLowerCase()),
  accepted: boolean().refine(value => value, "must be accepted"),
}).strict();

type Person = Infer<typeof Person>;
type Signup = Infer<typeof Signup>;

function greet({ name, age, role, address: { street }, tags }: Person): string {
  const years = age === undefined ? "of unknown age" : `${age.toFixed(0)} years old`;
  return `${name} (${role}), ${years}, ${street}, ${tags.length} tags`;
}

function report<T>(label: string, result: SafeResult<T>, show: (data: T) => string): void {
  if (result.success) {
    console.log(`${label}: ${show(result.data)}`);
    return;
  }
  console.log(`${label}: ${result.issues.length} issues`);
  for (const issue of result.issues) console.log(`  ${issue.code} ${formatIssue(issue)}`);
}

const ada = { name: "Ada", role: "admin", address: { street: "Main St 1", zip: "12345" } };
report("ada", Person.safeParse(ada), greet);
report("aged", Person.safeParse({ ...ada, age: 36, tags: ["math", "poetry"] }), greet);
report("broken", Person.safeParse({ name: "", role: "owner", age: 200, address: { street: "X", zip: "12a45" }, tags: ["ok", 5, null] }), greet);
report("text", Person.safeParse("Ada"), greet);

const input: unknown = JSON.parse(`{"name":"Bob","role":"member","email":"BOB@Example.com","accepted":true,"address":{"street":"High St","zip":"54321"}}`);
const signup: Signup = Signup.parse(input);
console.log(signup.email, greet(signup), "age" in signup, Object.keys(signup).join());
report("strict", Signup.safeParse({ ...ada, email: "nobody", accepted: false, admin: true, age: "old" }), ({ email }) => email);

const people = array(Person);
const list: Person[] = people.parse([ada, { ...ada, name: "Eve", tags: ["x"] }]);
console.log(list.map(person => person.name).join(" & "));
try {
  people.parse([ada, { ...ada, address: null }, 3]);
} catch (error) {
  if (error instanceof SchemaError) console.log(`${error.name}\n${error.message}`);
}
