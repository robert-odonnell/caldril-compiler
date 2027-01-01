import { createInput, createComputed, createCallback } from './react.ts'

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

function check(condition: boolean, detail: string): void {
  if (!condition) throw new Error(detail)
}

function equalStrings(actual: readonly string[], expected: readonly string[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} strings, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    if (actual[i] !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${actual[i]}`)
  }
}

function equalNumbers(actual: readonly number[], expected: readonly number[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} numbers, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    if (actual[i] !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${actual[i]}`)
  }
}

runCase("React module > input cells have a value", () => {
  const initialValue = 10
  const [input, _setInput] = createInput(initialValue)
  equalNumber(input(), initialValue)
})

runCase("React module > an input cell's value can be set", () => {
  const newValue = 20
  const [input, setInput] = createInput(4)
  setInput(newValue)
  equalNumber(input(), newValue)
})

runCase("React module > compute cells calculate initial value", () => {
  const [input] = createInput(1)
  const output = createComputed(() => input() + 1)
  equalNumber(output(), 2)
})

runCase("React module > compute cell takes inputs in correct order", () => {
  const [[one], [two]] = [createInput(1), createInput(2)]
  const output = createComputed(() => one() + two() * 10)
  equalNumber(output(), 21)
})

runCase("React module > compute cells update value when inputs are changed", () => {
  const [input, setInput] = createInput(1)
  const output = createComputed(() => input() + 1)
  setInput(3)
  equalNumber(output(), 4)
})

runCase("React module > compute cells can depend on other compute cells", () => {
  const [input, setInput] = createInput(1)
  const timesTwo = createComputed(() => input() * 2)
  const timesThirty = createComputed(() => input() * 30)
  const sum = createComputed(() => timesTwo() + timesThirty())
  equalNumber(sum(), 32)
  setInput(3)
  equalNumber(sum(), 96)
})

runCase("React module > compute cells fire callbacks", () => {
  const [input, setInput] = createInput(1)
  const output = createComputed(() => input() + 1)
  let value = 0
  createCallback(() => (value = output()))
  setInput(3)
  equalNumber(value, 4)
})

runCase("React module > callbacks fire only when output values change", () => {
  const [input, setInput] = createInput(1)
  const output = createComputed(
    () => (input() < 3 ? 111 : 222),
    undefined,
    true // i.e. equality check - don't propagate if value doesn't change
  )
  let value: number | undefined
  createCallback(() => (value = output()))
  value = undefined // discard initial value from registration
  setInput(2)
  check(value === undefined, "expected value to be undefined")
  setInput(4)
  equalNumber(value, 222)
})

runCase("React module > callbacks do not report already reported values", () => {
  const [input, setInput] = createInput(1)
  const output = createComputed(() => input() + 1)

  let value: number | undefined
  createCallback(() => (value = output()))

  setInput(2)
  equalNumber(value, 3)

  setInput(3)
  equalNumber(value, 4)
})

runCase("React module > callbacks can fire from multiple cells", () => {
  const [input, setInput] = createInput(1)
  const plus_one = createComputed(() => input() + 1)
  const minus_one = createComputed(() => input() - 1)

  let value1 = 0
  createCallback(() => (value1 = plus_one()))
  let value2 = 0
  createCallback(() => (value2 = minus_one()))

  setInput(10)
  equalNumber(value1, 11)
  equalNumber(value2, 9)
})

runCase("React module > static callbacks fire even if their own value has not changed", () => {
  const [input, setInput] = createInput(1)
  const output = createComputed(
    () => (input() < 3 ? 111 : 222),
    undefined,
    true // i.e. equality check - don't propagate if value doesn't change
  )
  const values: string[] = []
  createCallback(() => {
    const _dontCare = output()
    values.push('cell changed')
    return undefined
  })
  values.pop() // discard initial value from registration
  setInput(2)
  equalStrings(values, [])
  setInput(4)
  setInput(2)
  setInput(4)
  equalStrings(values, ['cell changed', 'cell changed', 'cell changed'])
})

runCase("React module > callbacks can be added and removed", () => {
  const [input, setInput] = createInput(11)
  const output = createComputed(() => input() + 1)

  const values1: number[] = []
  const unsubscribe1 = createCallback(() => values1.push(output()))
  values1.pop() // discard initial value from registration
  const values2: number[] = []
  createCallback(() => values2.push(output()))
  values2.pop() // discard initial value ...

  setInput(31)

  unsubscribe1()

  const values3: number[] = []
  createCallback(() => values3.push(output()))
  values3.pop() // discard initial value ...

  setInput(41)

  equalNumbers(values1, [32])
  equalNumbers(values2, [32, 42])
  equalNumbers(values3, [42])
})

runCase("React module > removing a callback multiple times doesn't interfere with other callbacks", () => {
  const [input, setInput] = createInput(1)
  const output = createComputed(() => input() + 1)

  const values1: number[] = []
  const unsubscribe1 = createCallback(() => values1.push(output()))
  values1.pop() // discard initial value from registration
  const values2: number[] = []
  createCallback(() => values2.push(output()))
  values2.pop() // discard initial value ...

  unsubscribe1()
  unsubscribe1()
  unsubscribe1()

  setInput(2)

  equalNumbers(values1, [])
  equalNumbers(values2, [3])
})

runCase("React module > callbacks should only be called once, even if multiple dependencies change", () => {
  const [input, setInput] = createInput(1)
  const plusOne = createComputed(() => input() + 1)
  const minusOne1 = createComputed(() => input() - 1)
  const minusOne2 = createComputed(() => minusOne1() - 1)
  const output = createComputed(() => plusOne() * minusOne2())

  const values: number[] = []
  createCallback(() => values.push(output()))
  values.pop() // discard initial value from registration

  setInput(4)

  equalNumbers(values, [10])
})

runCase("React module > callbacks should not be called if dependencies change but output value doesn't change", () => {
  const [input, setInput] = createInput(1)
  const plusOne = createComputed(() => input() + 1)
  const minusOne = createComputed(() => input() - 1)
  const alwaysTwo = createComputed(
    () => plusOne() - minusOne(),
    undefined,
    true // i.e. equality check - don't propagate if value doesn't change
  )

  const values: number[] = []
  createCallback(() => values.push(alwaysTwo()))
  values.pop() // discard initial value from registration

  setInput(2)
  setInput(3)
  setInput(4)
  setInput(5)

  equalNumbers(values, [])
})

console.log(`${passed} passed, ${failed} failed`)
