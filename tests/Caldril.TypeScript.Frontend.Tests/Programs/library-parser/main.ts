import { lazy, leftAssociative, literal, oneOf, ParseError, pair, regex, spaces, triple, type Parser } from "./parser";

const token = <S extends string>(text: S) => literal(text).trim();
const number = regex(/-?\d+(\.\d+)?/, "a number").trim().map(Number);

type Operator = "+" | "-" | "*" | "/";
const apply = (left: number, op: Operator, right: number): number => {
  switch (op) {
    case "+": return left + right;
    case "-": return left - right;
    case "*": return left * right;
    case "/": return left / right;
  }
};

const factor: Parser<number> = lazy(() => oneOf(number, token("(").then(sum).skip(token(")"))));
const product = leftAssociative(factor, token("*").or(token("/")), apply);
const sum: Parser<number> = leftAssociative(product, token("+").or(token("-")), apply);
const expression = spaces.then(sum);

for (const text of ["1 + 2 * 3", " (1 + 2) * 3 - 4 / 2", "10 - 3 - 2", "2 * (3", "1 +\n  x", "7 7"]) {
  try {
    console.log(JSON.stringify(text), expression.parse(text));
  } catch (error) {
    if (!(error instanceof ParseError)) throw error;
    console.log(error.message, error.index);
  }
}

type Json = null | boolean | number | string | Json[] | { [key: string]: Json };
const quoted = regex(/"(?:[^"\\]|\\.)*"/, "a string").trim().map((text) => JSON.parse(text) as string);
const value: Parser<Json> = lazy(() => oneOf<Json>(
  token("null").map(() => null),
  token("true").map(() => true),
  token("false").map(() => false),
  number.map((n) => n),
  quoted.map((text) => text),
  token("[").then(value.separatedBy(token(","))).skip(token("]")).map((items): Json => items),
  token("{").then(pair(quoted.skip(token(":")), value).separatedBy(token(","))).skip(token("}")).map((pairs) => Object.fromEntries(pairs)),
));

const parsed = spaces.then(value).parse('{ "name": "a\\nb", "list": [1, -2.5, [], {"x": null}], "yes": true }');
console.log(JSON.stringify(parsed));
for (const text of ["[1, 2", '{"a" 1}', "nul"]) {
  try {
    value.parse(text);
  } catch (error) {
    console.log((error as Error).message);
  }
}

const date = triple(regex(/\d{4}/, "a year"), literal("-").then(regex(/\d\d/, "a month")), literal("-").then(regex(/\d\d/, "a day")).optional());
const [year, month, day] = date.parse("2024-02");
console.log(year, month, day ?? "no day", date.map(([y]) => Number(y) + 1).parse("2024-02-03"));
console.log(token("a").many(2).parse("a a  a").length, token("a").else("none").parse(""));
