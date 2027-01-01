import { formatIssue, SchemaError, Walk } from "Schema/core.ts";
import { people, person, signup, type Person } from "Schema/types.ts";

function greet(data: Person): string {
  const age = data.age;
  const years = age === undefined ? "of unknown age" : `${age.toFixed(0)} years old`;
  return `${data.name} (${data.role}), ${years}, ${data.address.street}, ${data.tags.length} tags`;
}

function issues(label: string, walk: Walk): void {
  console.log(`${label}: ${walk.issues.length} issues`);
  for (const issue of walk.issues) console.log(`  ${issue.code} ${formatIssue(issue)}`);
}

function report(label: string, input: JsonValue): void {
  const walk = new Walk();
  const data = person(input, "", walk);
  if (data === undefined) issues(label, walk);
  else console.log(`${label}: ${greet(data)}`);
}

const address: JsonObject = { street: "Main St 1", zip: "12345" };
const ada: JsonObject = { name: "Ada", role: "admin", address };
report("ada", ada);
report("aged", { name: "Ada", role: "admin", address, age: 36, tags: ["math", "poetry"] });
report("broken", { name: "", role: "owner", age: 200, address: { street: "X", zip: "12a45" }, tags: ["ok", 5, null] });
report("text", "Ada");

const input: JsonObject = {
  name: "Bob", role: "member", email: "BOB@Example.com", accepted: true,
  address: { street: "High St", zip: "54321" },
};
const check = new Walk();
const bob = signup(input, check);
if (bob === undefined) throw new SchemaError(check.issues);
console.log(bob.email, greet(bob), "age" in bob, Object.keys(bob).join());
const strict = new Walk();
const invalid: JsonObject = { name: "Ada", role: "admin", address, email: "nobody", accepted: false, admin: true, age: "old" };
signup(invalid, strict);
issues("strict", strict);

const list = people([ada, { name: "Eve", role: "admin", address, tags: ["x"] }]);
console.log(list.map(item => item.name).join(" & "));
try {
  people([ada, { name: "Ada", role: "admin", address: null }, 3]);
} catch (error) {
  if (error instanceof SchemaError) console.log(`${error.name}\n${error.message}`);
  else throw error;
}
