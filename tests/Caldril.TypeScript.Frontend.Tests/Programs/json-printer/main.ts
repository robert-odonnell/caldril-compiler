import { NULL, arr, bool, equal, field, get, num, obj, str, type Json } from "./value.ts";
import { compact, pretty } from "./printer.ts";
import { parse, JsonSyntaxError } from "./parser.ts";

const doc = obj(
  field("name", str("caldril")),
  field("version", num(3.1)),
  field("stable", bool(false)),
  field("tags", arr(str("vm"), str("compiler"), str("typescript"))),
  field("owner", obj(field("handle", str("robert")), field("since", num(2024)))),
  field("notes", str('line one\nline "two"\ttabbed\\end')),
  field("empty", arr()),
  field("nothing", NULL),
  field("matrix", arr(arr(num(1), num(0)), arr(num(0), num(1)))),
  field("limits", obj(field("max", num(1e21)), field("min", num(-0.000001)), field("nan", num(NaN)))),
);

console.log(compact(doc));
console.log(pretty(doc, { indent: 2 }));
console.log(pretty(get(doc, ["owner"]) ?? NULL, { indent: 4, sortKeys: true }));
console.log(pretty(doc, { indent: 2, maxInlineWidth: 40 }));

for (const path of [["tags", 1], ["owner", "handle"], ["matrix", 1, 1], ["tags", 9], ["name", "x"]] as (string | number)[][]) {
  const found = get(doc, path);
  console.log(`${path.join(".")} -> ${found === undefined ? "(missing)" : compact(found)}`);
}

const text = compact(doc);
const roundTrip = parse(text);
console.log(`round trip equal: ${equal(doc, roundTrip)} (nan prints as null: ${compact(get(roundTrip, ["limits", "nan"]) ?? NULL)})`);

const source = `{
  "users": [
    {"id": 1, "name": "Ada", "admin": true, "langs": ["en", "fr"]},
    {"id": 2, "name": "Bj\\u00f6rn", "admin": false, "langs": []}
  ],
  "count": 2,
  "ratio": 6.02e23,
  "path": "C:\\\\temp\\/x"
}`;
const parsed = parse(source);
console.log(pretty(parsed, { indent: 2, maxInlineWidth: 60 }));
const users = get(parsed, ["users"]);
if (users !== undefined && users.kind === "array") {
  const names = users.items.map((user) => {
    const name = get(user, ["name"]);
    return name !== undefined && name.kind === "string" ? name.value : "?";
  });
  console.log(`user names: ${names.join(", ")}`);
}

function describe(value: Json): string {
  switch (value.kind) {
    case "array":
      return `array of ${value.items.length}`;
    case "object":
      return `object with ${value.fields.map((f) => f.key).join("/")}`;
    default:
      return value.kind;
  }
}
console.log(`top level: ${describe(parsed)}`);

for (const bad of ['{"a": 1,}', "[1 2]", '"open', "tru", '{"x": -}', "[1] x"]) {
  try {
    parse(bad);
    console.log(`accepted ${bad}`);
  } catch (e) {
    if (e instanceof JsonSyntaxError) {
      console.log(`rejected ${bad}: ${e.message}`);
    }
  }
}
