import { clean } from './phone-number.ts'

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

runCase("Phone Number > Cleanup user-entered phone numbers > cleans the number", () => {
  equalString(clean('(223) 456-7890'), '2234567890')
})

runCase("Phone Number > Cleanup user-entered phone numbers > cleans numbers with dots", () => {
  equalString(clean('223.456.7890'), '2234567890')
})

runCase("Phone Number > Cleanup user-entered phone numbers > cleans numbers with multiple spaces", () => {
  equalString(clean('223 456   7890   '), '2234567890')
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid when 9 digits", () => {
  throwsMessage(() => { clean('123456789') }, 'Must not be fewer than 10 digits', true)
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid when 11 digits does not start with a 1", () => {
  throwsMessage(() => { clean('22234567890') }, '11 digits must start with 1', true)
})

runCase("Phone Number > Cleanup user-entered phone numbers > valid when 11 digits and starting with 1", () => {
  equalString(clean('12234567890'), '2234567890')
})

runCase("Phone Number > Cleanup user-entered phone numbers > valid when 11 digits and starting with 1 even with punctuation", () => {
  equalString(clean('+1 (223) 456-7890'), '2234567890')
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid when more than 11 digits", () => {
  throwsMessage(() => { clean('321234567890') }, 'Must not be greater than 11 digits', true)
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid with letters", () => {
  throwsMessage(() => { clean('523-abc-7890') }, 'Letters not permitted', true)
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid with punctuations", () => {
  throwsMessage(() => { clean('523-@:!-7890') }, 'Punctuations not permitted', true)
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid if area code starts with 0", () => {
  throwsMessage(() => { clean('(023) 456-7890') }, 'Area code cannot start with zero', true)
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid if area code starts with 1", () => {
  throwsMessage(() => { clean('(123) 456-7890') }, 'Area code cannot start with one', true)
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid if exchange code starts with 0", () => {
  throwsMessage(() => { clean('(223) 056-7890') }, 'Exchange code cannot start with zero', true)
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid if exchange code starts with 1", () => {
  throwsMessage(() => { clean('(223) 156-7890') }, 'Exchange code cannot start with one', true)
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid if area code starts with 0 on valid 11-digit number", () => {
  throwsMessage(() => { clean('1 (023) 456-7890') }, 'Area code cannot start with zero', true)
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid if area code starts with 1 on valid 11-digit number", () => {
  throwsMessage(() => { clean('1 (123) 456-7890') }, 'Area code cannot start with one', true)
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid if exchange code starts with 0 on valid 11-digit number", () => {
  throwsMessage(() => { clean('1 (223) 056-7890') }, 'Exchange code cannot start with zero', true)
})

runCase("Phone Number > Cleanup user-entered phone numbers > invalid if exchange code starts with 1 on valid 11-digit number", () => {
  throwsMessage(() => { clean('1 (223) 156-7890') }, 'Exchange code cannot start with one', true)
})

console.log(`${passed} passed, ${failed} failed`)
