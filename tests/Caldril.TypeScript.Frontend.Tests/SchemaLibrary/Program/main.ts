import { string, number, boolean, literal, array, object, union, record, named, SchemaError, type Infer, type Schema } from "Schema/schema.ts";

const Address = object({ city: string(), zip: string().nullable() });
const UserSchema = object({
    name: string().refine(name => name !== "", "must not be empty"),
    age: number().optional(),
    tags: array(string()),
    role: union([literal("admin"), literal("user")]),
    active: boolean().default(true),
    address: Address.optional(),
});
type User = Infer<typeof UserSchema>;

function show(user: User): string { return `${user.name} ${user.age ?? "-"} [${user.tags.join()}] ${user.role} ${user.active} ${user.address?.city ?? "nowhere"}`; }

const made: User = { name: "bob", tags: [], role: "user", active: false };
console.log(show(made));
const read = UserSchema.parse(JSON.parse('{"name":"ann","age":30,"tags":["a","b"],"role":"admin","address":{"city":"Oslo","zip":null}}'));
console.log(show(read), read.address?.zip === null);
read.age = undefined;
console.log(show(read));
const bad = UserSchema.safeParse(JSON.parse('{"name":"","age":"1","tags":["a",3],"role":"x","address":{"zip":4}}'));
if (!bad.success) for (const issue of bad.issues) console.log(issue.path.join("."), "|", issue.message);
try { UserSchema.parse(7); } catch (error) { if (error instanceof SchemaError) console.log(error.message, error.issues.length); }
type Tag = Infer<typeof Tags>; const Tags = array(union([string(), number()])); const tags: Tag = Tags.parse(["a", 1]); console.log(tags);
const Names: Schema<string[]> = array(string()).refine(names => names.length > 0, "needs one"); const none = Names.safeParse([]); console.log(none.success ? "ok" : none.issues.at(0)?.message);
type On = Infer<Schema<boolean>>; const on: On = true; console.log(on);

const Settings = object({ theme: union([literal("dark"), literal("light")]).default("light"), size: number().refine(size => size > 0, "must be positive").optional() });
const settings: Infer<typeof Settings> = Settings.parse(JSON.parse('{"size":2}'));
console.log(settings.theme, settings.size);
const wrongSize = Settings.safeParse(JSON.parse('{"size":-2,"theme":"red"}'));
console.log(wrongSize.success ? "ok" : wrongSize.issues.map(issue => `${issue.path.join(".")}: ${issue.message}`).join("; "));
console.log(string().optional().safeParse(undefined).success, string().safeParse(undefined).success, string().nullable().safeParse(null).success);

const Scores = record(string().refine(name => name !== "", "must have a name"), number());
const scores: Infer<typeof Scores> = Scores.parse(JSON.parse('{"ann":1,"bob":2}'));
console.log(Object.keys(scores).join(), "bob" in scores ? scores["bob"] : undefined);
const noScores = Scores.safeParse(JSON.parse('{"":1,"bob":"2"}'));
console.log(noScores.success ? "ok" : noScores.issues.map(issue => `${issue.path.join(".")}: ${issue.message}`).join("; "));
const Groups = object({ groups: record(string(), object({ size: number() })), extra: object({}) });
const groups = Groups.parse(JSON.parse('{"groups":{"a":{"size":3}},"extra":{"x":1}}'));
console.log(groups.groups["a"]?.size, Object.keys(groups).join());
const Value = union([number(), union([string(), boolean()])]);
console.log(Value.parse(1), Value.parse("a"), Value.parse(true), Value.safeParse(null).success);
console.log(named({ id: 1 }, "ann"));
const Any = string().or(number()).or(array(string())); console.log(Any.parse("a"), Any.parse(2), Any.parse(["b"]), Any.safeParse(true).success);
const Id = union([number(), string(), boolean()]); type Id = Infer<typeof Id>; const ids: Id[] = array(Id).parse([1, "a", true]);
console.log(ids, Id.safeParse(null).success, ids.map(id => typeof id === "number" ? id + 1 : id));
const Four = object({ v: union([literal("a"), literal(2), object({ n: number() }), array(string())]) }); const four = Four.parse(JSON.parse('{ "v": { "n": 4 } }')); console.log(four.v, Four.safeParse(JSON.parse('{ "v": 3 }')).success);
