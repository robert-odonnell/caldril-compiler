import { Lexer } from "./lexer.ts";
import { Parser, SyntaxFailure } from "./parser.ts";
import { Environment, RuntimeError } from "./environment.ts";
import type { Context, Output } from "./nodes.ts";

class BufferedOutput implements Output {
  readonly lines: string[] = [];
  write(line: string): void {
    this.lines.push(line);
  }
}

function run(title: string, source: string): void {
  console.log(`== ${title}`);
  const out = new BufferedOutput();
  const ctx: Context = { env: new Environment(), out, steps: 0 };
  try {
    const program = new Parser(new Lexer(source).tokenize()).parseProgram();
    for (const statement of program) {
      statement.execute(ctx);
    }
  } catch (e) {
    if (e instanceof SyntaxFailure) {
      out.write(`syntax error: ${e.message}`);
    } else if (e instanceof RuntimeError) {
      out.write(`runtime error: ${e.message}`);
    } else {
      throw e;
    }
  }
  for (const line of out.lines) {
    console.log(`  ${line}`);
  }
  console.log(`  (${ctx.steps} loop steps)`);
}

run("factorial", `
fn fact(n) {
  if n <= 1 { return 1; }
  return n * fact(n - 1);
}
let i = 1;
while i <= 6 {
  print "fact(" + i + ") = " + fact(i);
  i = i + 1;
}
`);

run("fibonacci and gcd", `
fn fib(n) {
  let a = 0;
  let b = 1;
  while n > 0 {
    let t = a + b;
    a = b;
    b = t;
    n = n - 1;
  }
  return a;
}
fn gcd(a, b) {
  while b != 0 {
    let t = b;
    b = a % b;
    a = t;
  }
  return a;
}
print fib(20);
print gcd(1071, 462);
print fib(10) == 55 && gcd(12, 18) == 6;
`);

run("closures", `
fn counter() {
  let count = 0;
  fn next() {
    count = count + 1;
    return count;
  }
  return next;
}
let c = counter();
c();
c();
print "counter at " + c();
let d = counter();
print "fresh counter at " + d();
print counter;
`);

run("errors", `
let x = 10;
print x / 3;
print y;
`);

run("bad syntax", `
let x = (1 + 2;
`);

run("type error", `
print 1 + true;
`);
