import { ComplexNumber } from './complex-numbers.ts'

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

function equalNumbers(actual: readonly number[], expected: readonly number[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} numbers, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    const value = actual.at(i)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

function closeTo(actual: number, expected: number, digits: number = 2): void {
  if (!(actual === expected || Math.abs(actual - expected) < 0.5 * 10 ** -digits)) {
    throw new Error(`expected ${expected} within ${digits} decimal places, got ${actual}`)
  }
}

runCase("Complex numbers > Real part of a purely real number", () => {
  const expected = 1
  const actual = new ComplexNumber(1, 0).real

  equalNumber(actual, expected)
})

runCase("Complex numbers > Real part of a purely imaginary number", () => {
  const expected = 0
  const actual = new ComplexNumber(0, 1).real

  equalNumber(actual, expected)
})

runCase("Complex numbers > Real part of a number with real and imaginary part", () => {
  const expected = 1
  const actual = new ComplexNumber(1, 2).real

  equalNumber(actual, expected)
})

runCase("Complex numbers > Imaginary part of a purely real number", () => {
  const expected = 0
  const actual = new ComplexNumber(1, 0).imag

  equalNumber(actual, expected)
})

runCase("Complex numbers > Imaginary part of a purely imaginary number", () => {
  const expected = 1
  const actual = new ComplexNumber(0, 1).imag

  equalNumber(actual, expected)
})

runCase("Complex numbers > Imaginary part of a number with real and imaginary part", () => {
  const expected = 2
  const actual = new ComplexNumber(1, 2).imag

  equalNumber(actual, expected)
})

runCase("Complex numbers > Add purely real numbers", () => {
  const expected = new ComplexNumber(3, 0)
  const actual = new ComplexNumber(1, 0).add(new ComplexNumber(2, 0))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Add purely imaginary numbers", () => {
  const expected = new ComplexNumber(0, 3)
  const actual = new ComplexNumber(0, 1).add(new ComplexNumber(0, 2))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Add numbers with real and imaginary part", () => {
  const expected = new ComplexNumber(4, 6)
  const actual = new ComplexNumber(1, 2).add(new ComplexNumber(3, 4))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Subtract purely real numbers", () => {
  const expected = new ComplexNumber(-1, 0)
  const actual = new ComplexNumber(1, 0).sub(new ComplexNumber(2, 0))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Subtract purely imaginary numbers", () => {
  const expected = new ComplexNumber(0, -1)
  const actual = new ComplexNumber(0, 1).sub(new ComplexNumber(0, 2))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Subtract numbers with real and imaginary part", () => {
  const expected = new ComplexNumber(-2, -2)
  const actual = new ComplexNumber(1, 2).sub(new ComplexNumber(3, 4))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Multiply purely real numbers", () => {
  const expected = new ComplexNumber(2, 0)
  const actual = new ComplexNumber(1, 0).mul(new ComplexNumber(2, 0))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Multiply imaginary unit", () => {
  const expected = new ComplexNumber(-1, 0)
  const actual = new ComplexNumber(0, 1).mul(new ComplexNumber(0, 1))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Multiply purely imaginary numbers", () => {
  const expected = new ComplexNumber(-2, 0)
  const actual = new ComplexNumber(0, 1).mul(new ComplexNumber(0, 2))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Multiply numbers with real and imaginary part", () => {
  const expected = new ComplexNumber(-5, 10)
  const actual = new ComplexNumber(1, 2).mul(new ComplexNumber(3, 4))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Divide purely real numbers", () => {
  const expected = new ComplexNumber(0.5, 0)
  const actual = new ComplexNumber(1, 0).div(new ComplexNumber(2, 0))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Divide purely imaginary numbers", () => {
  const expected = new ComplexNumber(0.5, 0)
  const actual = new ComplexNumber(0, 1).div(new ComplexNumber(0, 2))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Divide numbers with real and imaginary part", () => {
  const expected = new ComplexNumber(0.44, 0.08)
  const actual = new ComplexNumber(1, 2).div(new ComplexNumber(3, 4))

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Absolute value of a positive purely real number", () => {
  const expected = 5
  const actual = new ComplexNumber(5, 0).abs

  equalNumber(actual, expected)
})

runCase("Complex numbers > Absolute value of a negative purely real number", () => {
  const expected = 5
  const actual = new ComplexNumber(-5, 0).abs

  equalNumber(actual, expected)
})

runCase("Complex numbers > Absolute value of a purely imaginary number with positive imaginary part", () => {
  const expected = 5
  const actual = new ComplexNumber(0, 5).abs

  equalNumber(actual, expected)
})

runCase("Complex numbers > Absolute value of a purely imaginary number with negative imaginary part", () => {
  const expected = 5
  const actual = new ComplexNumber(0, -5).abs

  equalNumber(actual, expected)
})

runCase("Complex numbers > Absolute value of a number with real and imaginary part", () => {
  const expected = 5
  const actual = new ComplexNumber(3, 4).abs

  equalNumber(actual, expected)
})

runCase("Complex numbers > Conjugate a purely real number", () => {
  const expected = new ComplexNumber(5, 0)
  const actual = new ComplexNumber(5, 0).conj

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Conjugate a purely imaginary number", () => {
  const expected = new ComplexNumber(0, -5)
  const actual = new ComplexNumber(0, 5).conj

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Conjugate a number with real and imaginary part", () => {
  const expected = new ComplexNumber(1, -1)
  const actual = new ComplexNumber(1, 1).conj

  equalNumbers([actual.real, actual.imag], [expected.real, expected.imag])
})

runCase("Complex numbers > Euler's identity/formula", () => {
  const expected = new ComplexNumber(-1, 0)
  const actual = new ComplexNumber(0, Math.PI).exp

  closeTo(actual.real, expected.real)
  closeTo(actual.imag, expected.imag)
})

runCase("Complex numbers > Exponential of 0", () => {
  const expected = new ComplexNumber(1, 0)
  const actual = new ComplexNumber(0, 0).exp

  closeTo(actual.real, expected.real)
  closeTo(actual.imag, expected.imag)
})

runCase("Complex numbers > Exponential of a purely real number", () => {
  const expected = new ComplexNumber(Math.E, 0)
  const actual = new ComplexNumber(1, 0).exp

  closeTo(actual.real, expected.real)
  closeTo(actual.imag, expected.imag)
})

console.log(`${passed} passed, ${failed} failed`)
