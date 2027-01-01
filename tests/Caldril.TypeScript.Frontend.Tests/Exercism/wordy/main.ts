import { answer } from './wordy.ts'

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

function throwsMessage(action: () => void, expected: string, exact: boolean): void {
  try {
    action()
  } catch (error) {
    if (error instanceof Error) {
      const matches = exact ? error.message === expected : error.message.includes(expected)
      if (matches) return
      throw new Error(`expected error message ${expected}, got ${error.message}`)
    }
    throw new Error(`expected Error with message ${expected}, got a different exception`)
  }
  throw new Error(`expected Error with message ${expected}, but nothing was thrown`)
}

runCase("Wordy > just a number", () => {
  equalNumber(answer('What is 5?'), 5)
})

runCase("Wordy > just a zero", () => {
  equalNumber(answer('What is 0?'), 0)
})

runCase("Wordy > just a negative number", () => {
  equalNumber(answer('What is -123?'), -123)
})

runCase("Wordy > addition", () => {
  equalNumber(answer('What is 1 plus 1?'), 2)
})

runCase("Wordy > addition with a left hand zero", () => {
  equalNumber(answer('What is 0 plus 2?'), 2)
})

runCase("Wordy > addition with a right hand zero", () => {
  equalNumber(answer('What is 3 plus 0?'), 3)
})

runCase("Wordy > more addition", () => {
  equalNumber(answer('What is 53 plus 2?'), 55)
})

runCase("Wordy > addition with negative numbers", () => {
  equalNumber(answer('What is -1 plus -10?'), -11)
})

runCase("Wordy > large addition", () => {
  equalNumber(answer('What is 123 plus 45678?'), 45801)
})

runCase("Wordy > subtraction", () => {
  equalNumber(answer('What is 4 minus -12?'), 16)
})

runCase("Wordy > multiplication", () => {
  equalNumber(answer('What is -3 multiplied by 25?'), -75)
})

runCase("Wordy > division", () => {
  equalNumber(answer('What is 33 divided by -3?'), -11)
})

runCase("Wordy > multiple additions", () => {
  equalNumber(answer('What is 1 plus 1 plus 1?'), 3)
})

runCase("Wordy > addition and subtraction", () => {
  equalNumber(answer('What is 1 plus 5 minus -2?'), 8)
})

runCase("Wordy > multiple subtraction", () => {
  equalNumber(answer('What is 20 minus 4 minus 13?'), 3)
})

runCase("Wordy > subtraction then addition", () => {
  equalNumber(answer('What is 17 minus 6 plus 3?'), 14)
})

runCase("Wordy > multiple multiplication", () => {
  equalNumber(answer('What is 2 multiplied by -2 multiplied by 3?'), -12)
})

runCase("Wordy > addition and multiplication", () => {
  equalNumber(answer('What is -3 plus 7 multiplied by -2?'), -8)
})

runCase("Wordy > multiple division", () => {
  equalNumber(answer('What is -12 divided by 2 divided by -3?'), 2)
})

runCase("Wordy > unknown operation", () => {
  throwsMessage(() => { answer('What is 52 cubed?') }, 'Unknown operation', true)
})

runCase("Wordy > Non math question", () => {
  throwsMessage(() => { answer('Who is the President of the United States?') }, 'Unknown operation', true)
})

runCase("Wordy > reject problem missing an operand", () => {
  throwsMessage(() => { answer('What is 1 plus?') }, 'Syntax error', true)
})

runCase("Wordy > reject problem with no operands or operators", () => {
  throwsMessage(() => { answer('What is?') }, 'Syntax error', true)
})

runCase("Wordy > reject two operations in a row", () => {
  throwsMessage(() => { answer('What is 1 plus plus 2?') }, 'Syntax error', true)
})

runCase("Wordy > reject two numbers in a row", () => {
  throwsMessage(() => { answer('What is 1 plus 2 1?') }, 'Syntax error', true)
})

runCase("Wordy > reject postfix notation", () => {
  throwsMessage(() => { answer('What is 1 2 plus?') }, 'Syntax error', true)
})

runCase("Wordy > reject prefix notation", () => {
  throwsMessage(() => { answer('What is plus 1 2?') }, 'Syntax error', true)
})

console.log(`${passed} passed, ${failed} failed`)
