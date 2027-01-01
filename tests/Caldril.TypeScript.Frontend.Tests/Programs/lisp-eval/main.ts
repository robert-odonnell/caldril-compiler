import { EvaluationError, LispError, ReadError } from "./errors.ts";
import { Interpreter } from "./evaluator.ts";
import { show } from "./values.ts";

/** Library procedures written in the language itself. */
const PRELUDE = `
(define (cadr xs) (car (cdr xs)))
(define (caddr xs) (car (cdr (cdr xs))))
(define (map f xs)                       ; not a tail call: the cons waits for the rest
  (if (null? xs) '() (cons (f (car xs)) (map f (cdr xs)))))
(define (filter keep? xs)
  (cond ((null? xs) '()) ((keep? (car xs)) (cons (car xs) (filter keep? (cdr xs)))) (else (filter keep? (cdr xs)))))
(define (fold f acc xs) (if (null? xs) acc (fold f (f acc (car xs)) (cdr xs))))
(define (range from to) (if (>= from to) '() (cons from (range (+ from 1) to))))
(define (assoc key table)
  (cond ((null? table) #f) ((eq? key (car (car table))) (car table)) (else (assoc key (cdr table)))))`;

const programs: readonly (readonly [string, string])[] = [
  ["factorial", `(define (fact n) (if (= n 0) 1 (* n (fact (- n 1)))))
    (list (fact 0) (fact 5) (fact 10) (fact 15))`],
  ["fibonacci", `(define (fib n) (if (< n 2) n (+ (fib (- n 1)) (fib (- n 2)))))
    (define (fib-iter n a b) (if (= n 0) a (fib-iter (- n 1) b (+ a b))))
    (list (map fib (range 0 9)) (fib-iter 60 0 1))`],
  ["map/filter/fold", `(define squares (map (lambda (x) (* x x)) (range 1 11)))
    (define (even? n) (= (remainder n 2) 0))
    (list squares (filter even? squares) (fold + 0 squares) (fold (lambda (acc x) (cons x acc)) '() (range 1 6)))`],
  ["association list", `(define stock '((apples 12) (pears 0) (plums 7)))
    (list (assoc 'pears stock) (assoc 'kiwis stock) (map car stock) (fold + 0 (map cadr stock)))`],
  ["counters", `(define (make-counter step)
      (let ((count 0)) (lambda () (begin (set! count (+ count step)) count))))
    (define by-one (make-counter 1))
    (define by-ten (make-counter 10))
    (list (by-one) (by-one) (by-ten) (by-one) (by-ten) by-one)`],
  ["lexical scope", `(define x 10)
    (define (global-x) x)
    (let ((x 2) (y 3))
      (let ((x 7) (z (+ x y)))          ; z sees the outer x
        (list x z (* z x) (global-x))))`],
  ["compose/curry", `(define (compose f g) (lambda (x) (f (g x))))
    (define (curry f a) (lambda (b) (f a b)))
    (map (compose (curry * 2) (curry + 1)) '(1 2 3 4))`],
  ["derivative", `(define (deriv e v)
      (cond ((number? e) 0)
            ((symbol? e) (if (eq? e v) 1 0))
            ((eq? (car e) '+) (list '+ (deriv (cadr e) v) (deriv (caddr e) v)))
            ((eq? (car e) '*) (list '+ (list '* (cadr e) (deriv (caddr e) v)) (list '* (deriv (cadr e) v) (caddr e))))
            (else (error "unknown operator" (car e)))))
    (deriv '(+ (* x x) (* 3 x)) 'x)`],
  ["quoted data", `(list 'a ''b "tab\\there \\"q\\"" '(1 2.5 -3) (cons 1 2) (- 0) car
          (if '() 'yes 'no) (eq? '(1) '(1)) (< 1 2 3) (< 1 3 2))`],
  ["insertion sort", `(define (insert x sorted)
      (cond ((null? sorted) (list x))
            ((<= x (car sorted)) (cons x sorted))
            (else (cons (car sorted) (insert x (cdr sorted))))))
    (fold (lambda (sorted x) (insert x sorted)) '() '(31 4 15 9 26 5 35 8 9 7))`],
  ["gcd, strings", `(define (gcd a b) (if (= b 0) a (gcd b (remainder a b))))
    (list (gcd 1071 462) (fold (lambda (text n) (string-append text " " (number->string (* n n)))) "squares:" (range 1 6)))`],
];

const tally = new Map<string, number>();

/** The printed value of the source's last form, or the error that stopped it. */
function report(interpreter: Interpreter, source: string): string {
  try {
    return show(interpreter.run(source));
  } catch (error) {
    if (!(error instanceof LispError)) throw error;
    const family = error instanceof EvaluationError ? "evaluation" : "read";
    tally.set(family, (tally.get(family) ?? 0) + 1);
    if (error instanceof ReadError) return `${error.name} at line ${error.line}, column ${error.column}: ${error.message}`;
    return `${error.name}: ${error.message}`;
  }
}

const lisp = new Interpreter();
lisp.run(PRELUDE);
console.log("-- programs");
for (const [title, source] of programs) {
  console.log(`${title.padEnd(17)} ${report(lisp, source)}`);
}

// Tail calls: the host's recursion depth stays the same however long the loop runs.
console.log("-- tail calls");
lisp.run(`
  (define (count-down n acc) (if (= n 0) acc (count-down (- n 1) (+ acc n))))
  (define (sum-to n) (if (= n 0) 0 (+ n (sum-to (- n 1)))))
  (define (even? n) (if (= n 0) #t (odd? (- n 1))))
  (define (odd? n) (if (= n 0) #f (even? (- n 1))))`);
const loops = ["(count-down 10 0)", "(count-down 2000 0)", "(sum-to 10)", "(sum-to 60)", "(list (even? 60) (odd? 60))"];
const depths: number[] = [];
for (const source of loops) {
  const value = report(lisp, source);
  depths.push(lisp.maxDepth);
  console.log(`${source.padEnd(32)} ${value.padEnd(9)} steps ${String(lisp.steps).padStart(6)}  host depth ${lisp.maxDepth}`);
}
const grown = depths[3] - depths[2];
console.log(`count-down keeps a constant host stack: ${depths[0] === depths[1]}; 50 more sum-to calls add ${grown} frames`);

const failing: readonly string[] = [
  "(define (area r)\n  (* r r)\n(area 2", "(string-append \"plum\" \"cake)", "(+ 1 2))", "(list 1 2abc 3)",
  "\"a\\qb\"", "(list 'a ')", "(if #true 1 2)",
  "(+ 1 (* 2 radius))", "(+ 1 \"two\")", "(car '())", "(length (cons 1 2))", "((lambda (x y) x) 1)", "(cons 1)", "(5 3)",
  "(if)", "(let ((x 1 2)) x)", "(quotient 7 0)", "(set! nowhere 1)", "(deriv '(- x 1) 'x)",
];
console.log("-- malformed text and failing programs");
for (const source of failing) {
  console.log(`${source.split("\n").join("\\n").padEnd(32)} ${report(lisp, source)}`);
}
const answer = report(lisp, "(list (fact 6) (by-one))");
const counts = `${tally.get("read") ?? 0} read errors, ${tally.get("evaluation") ?? 0} evaluation errors`;
console.log(`${counts}; the session still answers ${answer}`);
