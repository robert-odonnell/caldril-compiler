import { annotate } from './minesweeper.ts'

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

runCase("Minesweeper annotate > handles no rows", () => {
  equalStrings(annotate([]), [])
})

runCase("Minesweeper annotate > handles no columns", () => {
  equalStrings(annotate(['']), [''])
})

runCase("Minesweeper annotate > handles no mines", () => {
  const input = ['   ', '   ', '   ']
  const expected = ['   ', '   ', '   ']
  equalStrings(annotate(input), expected)
})

runCase("Minesweeper annotate > handles board with only mines", () => {
  const input = ['***', '***', '***']
  const expected = ['***', '***', '***']
  equalStrings(annotate(input), expected)
})

runCase("Minesweeper annotate > handles mine surrounded by spaces", () => {
  const input = ['   ', ' * ', '   ']
  const expected = ['111', '1*1', '111']
  equalStrings(annotate(input), expected)
})

runCase("Minesweeper annotate > handles space surrounded by mines", () => {
  const input = ['***', '* *', '***']
  const expected = ['***', '*8*', '***']
  equalStrings(annotate(input), expected)
})

runCase("Minesweeper annotate > handles horizontal line", () => {
  const input = [' * * ']
  const expected = ['1*2*1']
  equalStrings(annotate(input), expected)
})

runCase("Minesweeper annotate > handles horizontal line, mines at edges", () => {
  const input = ['*   *']
  const expected = ['*1 1*']
  equalStrings(annotate(input), expected)
})

runCase("Minesweeper annotate > handles vertical line", () => {
  const input = [' ', '*', ' ', '*', ' ']
  const expected = ['1', '*', '2', '*', '1']
  equalStrings(annotate(input), expected)
})

runCase("Minesweeper annotate > handles vertical line, mines at edges", () => {
  const input = ['*', ' ', ' ', ' ', '*']
  const expected = ['*', '1', ' ', '1', '*']
  equalStrings(annotate(input), expected)
})

runCase("Minesweeper annotate > handles cross", () => {
  const input = ['  *  ', '  *  ', '*****', '  *  ', '  *  ']
  const expected = [' 2*2 ', '25*52', '*****', '25*52', ' 2*2 ']
  equalStrings(annotate(input), expected)
})

runCase("Minesweeper annotate > handles large board", () => {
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

console.log(`${passed} passed, ${failed} failed`)
