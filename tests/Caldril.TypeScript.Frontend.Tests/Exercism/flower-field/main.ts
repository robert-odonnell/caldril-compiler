import { annotate } from './flower-field.ts'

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

function equalStrings(actual: readonly string[], expected: readonly string[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} strings, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    const value = actual.at(i)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

runCase("Flower Field annotate > handles no rows", () => {
  equalStrings(annotate([]), [])
})

runCase("Flower Field annotate > handles no columns", () => {
  equalStrings(annotate(['']), [''])
})

runCase("Flower Field annotate > handles no flowers", () => {
  const input = ['   ', '   ', '   ']
  const expected = ['   ', '   ', '   ']
  equalStrings(annotate(input), expected)
})

runCase("Flower Field annotate > handles garden full of flowers", () => {
  const input = ['***', '***', '***']
  const expected = ['***', '***', '***']
  equalStrings(annotate(input), expected)
})

runCase("Flower Field annotate > handles flower surrounded by spaces", () => {
  const input = ['   ', ' * ', '   ']
  const expected = ['111', '1*1', '111']
  equalStrings(annotate(input), expected)
})

runCase("Flower Field annotate > handles space surrounded by flowers", () => {
  const input = ['***', '* *', '***']
  const expected = ['***', '*8*', '***']
  equalStrings(annotate(input), expected)
})

runCase("Flower Field annotate > handles horizontal line", () => {
  const input = [' * * ']
  const expected = ['1*2*1']
  equalStrings(annotate(input), expected)
})

runCase("Flower Field annotate > handles horizontal line, flowers at edges", () => {
  const input = ['*   *']
  const expected = ['*1 1*']
  equalStrings(annotate(input), expected)
})

runCase("Flower Field annotate > handles vertical line", () => {
  const input = [' ', '*', ' ', '*', ' ']
  const expected = ['1', '*', '2', '*', '1']
  equalStrings(annotate(input), expected)
})

runCase("Flower Field annotate > handles vertical line, flowers at edges", () => {
  const input = ['*', ' ', ' ', ' ', '*']
  const expected = ['*', '1', ' ', '1', '*']
  equalStrings(annotate(input), expected)
})

runCase("Flower Field annotate > handles cross", () => {
  const input = ['  *  ', '  *  ', '*****', '  *  ', '  *  ']
  const expected = [' 2*2 ', '25*52', '*****', '25*52', ' 2*2 ']
  equalStrings(annotate(input), expected)
})

runCase("Flower Field annotate > handles large gardem", () => {
  const input = [' *  * ', '  *   ', '    * ', '   * *', ' *  * ', '      ']
  const expected = [
    '1*22*1',
    '12*322',
    ' 123*2',
    '112*4*',
    '1*22*2',
    '111111',
  ]
  equalStrings(annotate(input), expected)
})

runCase("Flower Field annotate > multiple adjacent flowers", () => {
  equalStrings(annotate([' ** ']), ['1**1'])
})

console.log(`${passed} passed, ${failed} failed`)
