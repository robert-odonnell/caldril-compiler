import { MlError, ParseError } from "./errors.ts";
import { Inferencer } from "./infer.ts";

/** Expressions that have a type. A long one is printed under the short label given first. */
const wellTyped: readonly (readonly [string, string])[] = [
  ["", "fun x -> x"],
  ["", "fun x y -> x"],
  ["", "fun f g x -> f (g x)"],
  ["", "fun f x y -> f y x"],
  ["", "fun x y z -> x z (y z)"],
  ["", "fun f x y -> f (x, y)"],
  ["", "fun f p -> f (fst p) (snd p)"],
  ["", "fun p -> (snd p, fst p)"],
  ["", "fun x y -> x = y"],
  ["", "[1; 2; 3]"],
  ["", "[]"],
  ["", "[fun x -> x + 1; fun y -> y * 2]"],
  ["", "fun x -> [[x]]"],
  ["", "fun x -> (x, (x, [x]))"],
  ["", "let id = fun x -> x in (id 1, id true)"],
  ["", "let pair x y = (x, y) in pair 1"],
  ["", "let twice f x = f (f x) in twice"],
  ["", "let twice f x = f (f x) in twice (fun n -> n + 1) 0"],
  ["", "let compose f g x = f (g x) in compose not (fun n -> n < 3)"],
  ["let rec fact", "let rec fact n = if n = 0 then 1 else n * fact (n - 1) in fact 5"],
  ["let rec map", "let rec map f xs = if null xs then [] else f (head xs) :: map f (tail xs) in map"],
  ["let rec fold", "let rec fold f acc xs = if null xs then acc else fold f (f acc (head xs)) (tail xs) in fold"],
  ["let rec filter", "let rec filter p xs = if null xs then [] else if p (head xs) then head xs :: filter p (tail xs) "
    + "else filter p (tail xs) in filter"],
  ["let rec zip", "let rec zip xs ys = if null xs then [] else (head xs, head ys) :: zip (tail xs) (tail ys) in zip"],
  ["length, used at two types", "let rec length xs = if null xs then 0 else 1 + length (tail xs) in (length [1; 2], length [true])"],
];

const illTyped: readonly string[] = [
  "1 + true",
  "if 1 then 2 else 3",
  "if true then 1 else false",
  "[1; true]",
  "1 2",
  "fun f -> (f 1, f true)",
  "fun x -> x x",
  "let rec f x = f in f",
  "let x = 5 in y + x",
  "if true then [] else 1",
  "fun -> x",
  "let x = in x",
  "(1, 2",
  "if x then 1",
  "3 $ 4",
  "12ab + 1",
];

const inferencer = new Inferencer();
const builtinVariables = inferencer.variableCount;

console.log("-- principal types");
for (const [label, source] of wellTyped) {
  console.log(`${(label === "" ? source : label).padEnd(59)} : ${inferencer.typeOf(source)}`);
}

console.log("-- rejected");
let syntaxErrors = 0;
for (const source of illTyped) {
  try {
    console.log(`${source.padEnd(26)} : ${inferencer.typeOf(source)} (should have been rejected)`);
  } catch (error) {
    if (!(error instanceof MlError)) throw error;
    if (error instanceof ParseError) syntaxErrors += 1;
    console.log(`${source.padEnd(26)} ${error.name}: ${error.message}`);
  }
}

const created = inferencer.variableCount - builtinVariables;
console.log(`${wellTyped.length} typed; ${illTyped.length} rejected, ${syntaxErrors} of them by the parser; ${created} type variables created`);
