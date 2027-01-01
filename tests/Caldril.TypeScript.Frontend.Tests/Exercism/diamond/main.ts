import { makeDiamond } from './diamond.ts'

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

function equalString(actual: string | undefined, expected: string | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

function diamondify(parts: TemplateStringsArray): string {
  // prettier-ignore
  return (
    (parts.at(0) ?? '')
      .trim()                   // Remove leading and trailing whitespace
      .split('\n')              // Consider each row
      .map((line) => {
        return line
          .trim()               // Remove whitespace at start (and end)
          .replace(/·/g, ' ')   // Use spaces instead of ·
      })
      .filter((row) => row.length !== 0)          // Remove empty rows (if any)
      .join('\n') +             // Turn back into a single string
    '\n'                        // Should have a final newline
  )
}

runCase("Make diamond function > test letter A", () => {
  const result = 'A\n'
  equalString(makeDiamond('A'), result)
})

runCase("Make diamond function > test letter C", () => {
  const result = diamondify`
    ··A··
    ·B·B·
    C···C
    ·B·B·
    ··A··
  `
  equalString(makeDiamond('C'), result)
})

runCase("Make diamond function > test letter E", () => {
  const result = diamondify`
    ····A····
    ···B·B···
    ··C···C··
    ·D·····D·
    E·······E
    ·D·····D·
    ··C···C··
    ···B·B···
    ····A····
  `
  equalString(makeDiamond('E'), result)
})

console.log(`${passed} passed, ${failed} failed`)
