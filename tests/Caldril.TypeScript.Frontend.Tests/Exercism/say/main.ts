import { sayInEnglish } from './say.ts'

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

runCase("say > zero", () => {
  equalString(sayInEnglish(0), 'zero')
})

runCase("say > one", () => {
  equalString(sayInEnglish(1), 'one')
})

runCase("say > fourteen", () => {
  equalString(sayInEnglish(14), 'fourteen')
})

runCase("say > twenty", () => {
  equalString(sayInEnglish(20), 'twenty')
})

runCase("say > twenty-two", () => {
  equalString(sayInEnglish(22), 'twenty-two')
})

runCase("say > thirty", () => {
  equalString(sayInEnglish(30), 'thirty')
})

runCase("say > ninety-nine", () => {
  equalString(sayInEnglish(99), 'ninety-nine')
})

runCase("say > one hundred", () => {
  equalString(sayInEnglish(100), 'one hundred')
})

runCase("say > one hundred twenty-three", () => {
  equalString(sayInEnglish(123), 'one hundred twenty-three')
})

runCase("say > two hundred", () => {
  equalString(sayInEnglish(200), 'two hundred')
})

runCase("say > nine hundred ninety-nine", () => {
  equalString(sayInEnglish(999), 'nine hundred ninety-nine')
})

runCase("say > one thousand", () => {
  equalString(sayInEnglish(1000), 'one thousand')
})

runCase("say > one thousand two hundred thirty-four", () => {
  equalString(sayInEnglish(1234), 'one thousand two hundred thirty-four')
})

runCase("say > one million", () => {
  equalString(sayInEnglish(1000000), 'one million')
})

runCase("say > one million two", () => {
  equalString(sayInEnglish(1000002), 'one million two')
})

runCase("say > one million two thousand three hundred forty-five", () => {
  equalString(sayInEnglish(1002345), 'one million two thousand three hundred forty-five')
})

runCase("say > one billion", () => {
  equalString(sayInEnglish(1000000000), 'one billion')
})

runCase("say > a really big number", () => {
  let expected = 'nine hundred eighty-seven billion '
  expected += 'six hundred fifty-four million '
  expected += 'three hundred twenty-one thousand '
  expected += 'one hundred twenty-three'
  equalString(sayInEnglish(987654321123), expected)
})

runCase("say > raises an error below zero", () => {
  throwsMessage(() => {
    sayInEnglish(-1)
  }, 'Number must be between 0 and 999,999,999,999.', false)
})

runCase("say > raises an error above 999,999,999,999", () => {
  throwsMessage(() => {
    sayInEnglish(1000000000000)
  }, 'Number must be between 0 and 999,999,999,999.', false)
})

console.log(`${passed} passed, ${failed} failed`)
