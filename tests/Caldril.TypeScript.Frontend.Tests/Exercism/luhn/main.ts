import { valid } from './luhn.ts'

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

runCase("Luhn > single digit strings can not be valid", () => {
  equalBoolean(valid('1'), false)
})

runCase("Luhn > a single zero is invalid", () => {
  equalBoolean(valid('0'), false)
})

runCase("Luhn > a simple valid SIN that remains valid if reversed", () => {
  equalBoolean(valid('059'), true)
})

runCase("Luhn > a simple valid SIN that becomes invalid if reversed", () => {
  equalBoolean(valid('59'), true)
})

runCase("Luhn > a valid Canadian SIN", () => {
  equalBoolean(valid('055 444 285'), true)
})

runCase("Luhn > invalid Canadian SIN", () => {
  equalBoolean(valid('055 444 286'), false)
})

runCase("Luhn > invalid credit card", () => {
  equalBoolean(valid('8273 1232 7352 0569'), false)
})

runCase("Luhn > invalid long number with an even remainder", () => {
  equalBoolean(valid('1 2345 6789 1234 5678 9012'), false)
})

runCase("Luhn > invalid long number with a remainder divisible by 5", () => {
  equalBoolean(valid('1 2345 6789 1234 5678 9013'), false)
})

runCase("Luhn > valid number with an even number of digits", () => {
  equalBoolean(valid('095 245 88'), true)
})

runCase("Luhn > valid number with an odd number of spaces", () => {
  equalBoolean(valid('234 567 891 234'), true)
})

runCase("Luhn > valid strings with a non-digit added at the end become invalid", () => {
  equalBoolean(valid('059a'), false)
})

runCase("Luhn > valid strings with punctuation included become invalid", () => {
  equalBoolean(valid('055-444-285'), false)
})

runCase("Luhn > valid strings with symbols included become invalid", () => {
  equalBoolean(valid('055# 444$ 285'), false)
})

runCase("Luhn > single zero with space is invalid", () => {
  equalBoolean(valid(' 0'), false)
})

runCase("Luhn > more than a single zero is valid", () => {
  equalBoolean(valid('0000 0'), true)
})

runCase("Luhn > input digit 9 is correctly converted to output digit 9", () => {
  equalBoolean(valid('091'), true)
})

runCase("Luhn > very long input is valid", () => {
  equalBoolean(valid('9999999999 9999999999 9999999999 9999999999'), true)
})

runCase("Luhn > valid luhn with an odd number of digits and non zero first digit", () => {
  equalBoolean(valid('109'), true)
})

runCase("Luhn > using ascii value for non-doubled non-digit isn't allowed", () => {
  equalBoolean(valid('055b 444 285'), false)
})

runCase("Luhn > using ascii value for doubled non-digit isn't allowed", () => {
  equalBoolean(valid(':9'), false)
})

runCase("Luhn > non-numeric, non-space char in the middle with a sum that's divisible by 10 isn't allowed", () => {
  equalBoolean(valid('59%59'), false)
})

console.log(`${passed} passed, ${failed} failed`)
