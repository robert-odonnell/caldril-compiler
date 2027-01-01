import { assemble, AssemblyError } from "./assembler.ts";
import { describe } from "./instructions.ts";
import { Machine, MachineFault } from "./machine.ts";

const FACTORIAL = `
; iterative factorial of 10
        push 10
        store 0        ; n
        push 1
        store 1        ; acc
loop:   load 0
        jz done
        load 1
        load 0
        mul
        store 1
        load 0
        push 1
        sub
        store 0
        jmp loop
done:   load 1
        print
        halt
`;

const FIBONACCI = `
; recursive fibonacci: argument and result travel on the stack
        push 0
        store 0
next:   load 0
        push 12
        lt
        jz end
        load 0
        call fib
        print
        load 0
        push 1
        add
        store 0
        jmp next
end:    halt

fib:    store 0
        load 0
        push 2
        lt
        jz recurse
        load 0
        ret
recurse:
        load 0
        push 1
        sub
        call fib
        load 0
        push 2
        sub
        call fib
        add
        ret
`;

const GCD = `
        push 1071
        push 462
        call gcd
        print
        push 17
        push 5
        call gcd
        print
        push -7
        push 2
        div
        print
        push -7
        push 2
        mod
        print
        halt
gcd:    store 1
        store 0
again:  load 1
        jz out
        load 0
        load 1
        mod
        load 1
        store 0
        store 1
        jmp again
out:    load 0
        ret
`;

const PRIMES = `
        push 2
        store 0
outer:  load 0
        push 40
        lt
        jz finish
        push 2
        store 1
inner:  load 1
        load 1
        mul
        load 0
        gt
        jnz prime
        load 0
        load 1
        mod
        jz composite
        load 1
        push 1
        add
        store 1
        jmp inner
prime:  load 0
        print
composite:
        load 0
        push 1
        add
        store 0
        jmp outer
finish: halt
`;

function runProgram(name: string, source: string, stepLimit: number): void {
  try {
    const program = assemble(source);
    const machine = new Machine(program, stepLimit);
    const result = machine.run();
    console.log(name + ": " + result.output.join(" "));
    console.log(
      "  " +
        String(program.instructions.length) +
        " instructions, " +
        String(result.steps) +
        " steps, stack depth " +
        String(result.maxDepth) +
        ", call depth " +
        String(result.maxCalls),
    );
  } catch (error) {
    if (error instanceof AssemblyError) {
      console.log(name + ": assembly error on " + error.message);
    } else if (error instanceof MachineFault) {
      console.log(name + ": fault: " + error.message);
    } else {
      throw error;
    }
  }
}

runProgram("factorial", FACTORIAL, 1000);
runProgram("fibonacci", FIBONACCI, 20000);
runProgram("gcd", GCD, 1000);
runProgram("primes", PRIMES, 5000);

const listing = assemble("start: push 3\n dup\n mul\n print\n jmp start2\nstart2: halt\n");
console.log("listing:");
listing.instructions.forEach((instruction, index) => {
  console.log("  " + String(index).padStart(2, "0") + "  " + describe(instruction));
});
const labelNames = Array.from(listing.labels.keys()).sort();
console.log("labels: " + labelNames.map((n) => n + "=" + String(listing.labels.get(n))).join(", "));

runProgram("underflow", "push 1\nadd\nhalt\n", 100);
runProgram("divide", "push 4\npush 0\ndiv\nhalt\n", 100);
runProgram("runaway", "spin: jmp spin\n", 50);
runProgram("no-halt", "push 1\npop\n", 100);
runProgram("deep", "down: call down\n", 1000);
runProgram("stray-return", "ret\n", 100);
runProgram("bad-word", "push 1\nfrobnicate\n", 100);
runProgram("bad-label", "jmp nowhere\n", 100);
runProgram("twice", "a: push 1\na: halt\n", 100);
runProgram("bad-slot", "load 16\nhalt\n", 100);
runProgram("bad-number", "push 1.5\nhalt\n", 100);
runProgram("extra", "pop 3\n", 100);
