import { Rational } from './rational-numbers.ts'

let passed = 0
let failed = 0

function runCase(label: string, body: () => void): void {
  try {
    body()
    passed++
    console.log(`ok ${label}`)
  } catch (error) {
    failed++
    const detail = error instanceof Error ? error.message : 'unexpected thrown object'
    console.log(`FAIL ${label}: ${detail}`)
  }
}

function equalNumber(actual: number | null | undefined, expected: number | null | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

function closeTo(actual: number, expected: number, digits: number = 2): void {
  if (!(actual === expected || Math.abs(actual - expected) < 0.5 * 10 ** -digits)) {
    throw new Error(`expected ${expected} within ${digits} decimal places, got ${actual}`)
  }
}

function assertRational(
  actual: Rational,
  expectedNumerator: number,
  expectedDenominator: number
): void {
  equalNumber(actual.numerator, expectedNumerator)
  equalNumber(actual.denominator, expectedDenominator)
}

runCase("Addition > Add two positive rational numbers", () => {
  const actual = new Rational(1, 2).add(new Rational(2, 3))
  assertRational(actual, 7, 6)
})

runCase("Addition > Add a positive rational number and a negative rational number", () => {
  const actual = new Rational(1, 2).add(new Rational(-2, 3))
  assertRational(actual, -1, 6)
})

runCase("Addition > Add two negative rational numbers", () => {
  const actual = new Rational(-1, 2).add(new Rational(-2, 3))
  assertRational(actual, -7, 6)
})

runCase("Addition > Add a rational number to its additive inverse", () => {
  const actual = new Rational(1, 2).add(new Rational(-1, 2))
  assertRational(actual, 0, 1)
})

runCase("Subtraction > Subtract two positive rational numbers", () => {
  const actual = new Rational(1, 2).sub(new Rational(2, 3))
  assertRational(actual, -1, 6)
})

runCase("Subtraction > Subtract a positive rational number and a negative rational number", () => {
  const actual = new Rational(1, 2).sub(new Rational(-2, 3))
  assertRational(actual, 7, 6)
})

runCase("Subtraction > Subtract two negative rational numbers", () => {
  const actual = new Rational(-1, 2).sub(new Rational(-2, 3))
  assertRational(actual, 1, 6)
})

runCase("Subtraction > Subtract a rational number from itself", () => {
  const actual = new Rational(1, 2).sub(new Rational(1, 2))
  assertRational(actual, 0, 1)
})

runCase("Multiplication > Multiply two positive rational numbers", () => {
  const actual = new Rational(1, 2).mul(new Rational(2, 3))
  assertRational(actual, 1, 3)
})

runCase("Multiplication > Multiply a negative rational number by a positive rational number", () => {
  const actual = new Rational(-1, 2).mul(new Rational(2, 3))
  assertRational(actual, -1, 3)
})

runCase("Multiplication > Multiply two negative rational numbers", () => {
  const actual = new Rational(-1, 2).mul(new Rational(-2, 3))
  assertRational(actual, 1, 3)
})

runCase("Multiplication > Multiply a rational number by its reciprocal", () => {
  const actual = new Rational(1, 2).mul(new Rational(2, 1))
  assertRational(actual, 1, 1)
})

runCase("Multiplication > Multiply a rational number by 1", () => {
  const actual = new Rational(1, 2).mul(new Rational(1, 1))
  assertRational(actual, 1, 2)
})

runCase("Multiplication > Multiply a rational number by 0", () => {
  const actual = new Rational(1, 2).mul(new Rational(0, 1))
  assertRational(actual, 0, 1)
})

runCase("Division > Divide two positive rational numbers", () => {
  const actual = new Rational(1, 2).div(new Rational(2, 3))
  assertRational(actual, 3, 4)
})

runCase("Division > Divide a positive rational number by a negative rational number", () => {
  const actual = new Rational(1, 2).div(new Rational(-2, 3))
  assertRational(actual, -3, 4)
})

runCase("Division > Divide two negative rational numbers", () => {
  const actual = new Rational(-1, 2).div(new Rational(-2, 3))
  assertRational(actual, 3, 4)
})

runCase("Division > Divide a rational number by 1", () => {
  const actual = new Rational(1, 2).div(new Rational(1, 1))
  assertRational(actual, 1, 2)
})

runCase("Absolute value > Absolute value of a positive rational number", () => {
  const actual = new Rational(1, 2).abs()
  assertRational(actual, 1, 2)
})

runCase("Absolute value > Absolute value of a positive rational number with negative numerator and denominator", () => {
  const actual = new Rational(-1, -2).abs()
  assertRational(actual, 1, 2)
})

runCase("Absolute value > Absolute value of a negative rational number", () => {
  const actual = new Rational(-1, 2).abs()
  assertRational(actual, 1, 2)
})

runCase("Absolute value > Absolute value of a negative rational number with negative denominator", () => {
  const actual = new Rational(1, -2).abs()
  assertRational(actual, 1, 2)
})

runCase("Absolute value > Absolute value of zero", () => {
  const actual = new Rational(0, 1).abs()
  assertRational(actual, 0, 1)
})

runCase("Absolute value > Absolute value of a rational number is reduced to lowest terms", () => {
  const actual = new Rational(2, 4).abs()
  assertRational(actual, 1, 2)
})

runCase("Exponentiation of a rational number > Raise a positive rational number to a positive integer power", () => {
  const actual = new Rational(1, 2).exprational(3)
  assertRational(actual, 1, 8)
})

runCase("Exponentiation of a rational number > Raise a negative rational number to a positive integer power", () => {
  const actual = new Rational(-1, 2).exprational(3)
  assertRational(actual, -1, 8)
})

runCase("Exponentiation of a rational number > Raise a positive rational number to a negative integer power", () => {
  const actual = new Rational(3, 5).exprational(-2)
  assertRational(actual, 25, 9)
})

runCase("Exponentiation of a rational number > Raise a negative rational number to an even negative integer power", () => {
  const actual = new Rational(-3, 5).exprational(-2)
  assertRational(actual, 25, 9)
})

runCase("Exponentiation of a rational number > Raise a negative rational number to an odd negative integer power", () => {
  const actual = new Rational(-3, 5).exprational(-3)
  assertRational(actual, -125, 27)
})

runCase("Exponentiation of a rational number > Raise zero to an integer power", () => {
  const actual = new Rational(0, 1).exprational(5)
  assertRational(actual, 0, 1)
})

runCase("Exponentiation of a rational number > Raise one to an integer power", () => {
  const actual = new Rational(1, 1).exprational(4)
  assertRational(actual, 1, 1)
})

runCase("Exponentiation of a rational number > Raise a positive rational number to the power of zero", () => {
  const actual = new Rational(1, 2).exprational(0)
  assertRational(actual, 1, 1)
})

runCase("Exponentiation of a rational number > Raise a negative rational number to the power of zero", () => {
  const actual = new Rational(-1, 2).exprational(0)
  assertRational(actual, 1, 1)
})

runCase("Exponentiation of a real number to a rational number > Raise a real number to a positive rational number", () => {
  const actual = new Rational(4, 3).expreal(8)
  closeTo(actual, 16.0, 10)
})

runCase("Exponentiation of a real number to a rational number > Raise a real number to a negative rational number", () => {
  const actual = new Rational(-1, 2).expreal(9)
  closeTo(actual, 1.0 / 3.0, 10)
})

runCase("Exponentiation of a real number to a rational number > Raise a real number to a zero rational number", () => {
  const actual = new Rational(0, 1).expreal(2)
  closeTo(actual, 1.0, 10)
})

runCase("Reduction to lowest terms > Reduce a positive rational number to lowest terms", () => {
  const actual = new Rational(2, 4).reduce()
  assertRational(actual, 1, 2)
})

runCase("Reduction to lowest terms > Reduce places the minus sign on the numerator", () => {
  const actual = new Rational(3, -4).reduce()
  assertRational(actual, -3, 4)
})

runCase("Reduction to lowest terms > Reduce a negative rational number to lowest terms", () => {
  const actual = new Rational(-4, 6).reduce()
  assertRational(actual, -2, 3)
})

runCase("Reduction to lowest terms > Reduce a rational number with a negative denominator to lowest terms", () => {
  const actual = new Rational(3, -9).reduce()
  assertRational(actual, -1, 3)
})

runCase("Reduction to lowest terms > Reduce zero to lowest terms", () => {
  const actual = new Rational(0, 6).reduce()
  assertRational(actual, 0, 1)
})

runCase("Reduction to lowest terms > Reduce an integer to lowest terms", () => {
  const actual = new Rational(-14, 7).reduce()
  assertRational(actual, -2, 1)
})

runCase("Reduction to lowest terms > Reduce one to lowest terms", () => {
  const actual = new Rational(13, 13).reduce()
  assertRational(actual, 1, 1)
})

console.log(`${passed} passed, ${failed} failed`)
