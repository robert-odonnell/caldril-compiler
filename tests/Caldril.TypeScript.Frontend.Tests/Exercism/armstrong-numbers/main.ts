import { isArmstrongNumber } from './armstrong-numbers.ts'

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

runCase("Armstrong Numbers > Single-digit numbers are Armstrong numbers", () => {
  equalBoolean(isArmstrongNumber(5), true)
})

runCase("Armstrong Numbers > There are no two-digit Armstrong numbers", () => {
  equalBoolean(isArmstrongNumber(10), false)
})

runCase("Armstrong Numbers > Three-digit number that is an Armstrong number", () => {
  equalBoolean(isArmstrongNumber(153), true)
})

runCase("Armstrong Numbers > Three-digit number that is not an Armstrong number", () => {
  equalBoolean(isArmstrongNumber(100), false)
})

runCase("Armstrong Numbers > Four-digit number that is an Armstrong number", () => {
  equalBoolean(isArmstrongNumber(9474), true)
})

runCase("Armstrong Numbers > Four-digit number that is not an Armstrong number", () => {
  equalBoolean(isArmstrongNumber(9475), false)
})

runCase("Armstrong Numbers > Seven-digit number that is an Armstrong number", () => {
  equalBoolean(isArmstrongNumber(9926315), true)
})

runCase("Armstrong Numbers > Seven-digit number that is not an Armstrong number", () => {
  equalBoolean(isArmstrongNumber(9926314), false)
})

runCase("Armstrong Numbers > Armstrong number containing seven zeroes", () => {
  equalBoolean(isArmstrongNumber(BigInt('186709961001538790100634132976990')), true)
})

runCase("Armstrong Numbers > The largest and last Armstrong number", () => {
  equalBoolean(isArmstrongNumber(BigInt('115132219018763992565095597973971522401')), true)
})

console.log(`${passed} passed, ${failed} failed`)
