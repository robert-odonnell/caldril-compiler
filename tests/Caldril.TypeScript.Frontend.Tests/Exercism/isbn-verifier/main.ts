import { isValid } from './isbn-verifier.ts'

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

function equalBoolean(actual: boolean, expected: boolean): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("ISBN Verifier > valid isbn", () => {
  equalBoolean(isValid('3-598-21508-8'), true)
})

runCase("ISBN Verifier > invalid isbn check digit", () => {
  equalBoolean(isValid('3-598-21508-9'), false)
})

runCase("ISBN Verifier > valid isbn with a check digit of 10", () => {
  equalBoolean(isValid('3-598-21507-X'), true)
})

runCase("ISBN Verifier > check digit is a character other than X", () => {
  equalBoolean(isValid('3-598-21507-A'), false)
})

runCase("ISBN Verifier > invalid check digit in isbn is not treated as zero", () => {
  equalBoolean(isValid('4-598-21507-B'), false)
})

runCase("ISBN Verifier > invalid character in isbn is not treated as zero", () => {
  equalBoolean(isValid('3-598-2K507-0'), false)
})

runCase("ISBN Verifier > X is only valid as a check digit", () => {
  equalBoolean(isValid('3-598-2X507-9'), false)
})

runCase("ISBN Verifier > only one check digit is allowed", () => {
  equalBoolean(isValid('3-598-21508-96'), false)
})

runCase("ISBN Verifier > X is not substituted by the value 10", () => {
  equalBoolean(isValid('3-598-2X507-5'), false)
})

runCase("ISBN Verifier > valid isbn without separating dashes", () => {
  equalBoolean(isValid('3598215088'), true)
})

runCase("ISBN Verifier > isbn without separating dashes and X as check digit", () => {
  equalBoolean(isValid('359821507X'), true)
})

runCase("ISBN Verifier > isbn without check digit and dashes", () => {
  equalBoolean(isValid('359821507'), false)
})

runCase("ISBN Verifier > too long isbn", () => {
  equalBoolean(isValid('3-598-21507-XX'), false)
})

runCase("ISBN Verifier > too long isbn and no dashes", () => {
  equalBoolean(isValid('3598215078X'), false)
})

runCase("ISBN Verifier > too short isbn", () => {
  equalBoolean(isValid('00'), false)
})

runCase("ISBN Verifier > isbn without check digit", () => {
  equalBoolean(isValid('3-598-21507'), false)
})

runCase("ISBN Verifier > check digit of X should not be used for 0", () => {
  equalBoolean(isValid('3-598-21515-X'), false)
})

runCase("ISBN Verifier > empty isbn", () => {
  equalBoolean(isValid(''), false)
})

runCase("ISBN Verifier > input is 9 characters", () => {
  equalBoolean(isValid('134456729'), false)
})

runCase("ISBN Verifier > invalid characters are not ignored after checking length", () => {
  equalBoolean(isValid('3132P34035'), false)
})

runCase("ISBN Verifier > invalid characters are not ignored before checking length", () => {
  equalBoolean(isValid('3598P215088'), false)
})

runCase("ISBN Verifier > input is too long but contains a valid isbn", () => {
  equalBoolean(isValid('98245726788'), false)
})

console.log(`${passed} passed, ${failed} failed`)
