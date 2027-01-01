import { proverb } from './proverb.ts'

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

runCase("Proverb > a single consequence", () => {
  const expected = `For want of a nail the shoe was lost.\nAnd all for the want of a nail.`
  equalString(proverb('nail', 'shoe'), expected)
})

runCase("Proverb > a short chain of consequences", () => {
  const expected = `For want of a nail the shoe was lost.\nFor want of a shoe the horse was lost.\nAnd all for the want of a nail.`
  equalString(proverb('nail', 'shoe', 'horse'), expected)
})

runCase("Proverb > a longer chain of consequences", () => {
  const expected = `For want of a nail the shoe was lost.\nFor want of a shoe the horse was lost.\nFor want of a horse the rider was lost.\nAnd all for the want of a nail.`
  equalString(proverb('nail', 'shoe', 'horse', 'rider'), expected)
})

runCase("Proverb > proverb function does not hard code the rhyme dictionary", () => {
  const expected = `For want of a key the value was lost.\nAnd all for the want of a key.`
  equalString(proverb('key', 'value'), expected)
})

runCase("Proverb > the whole proverb", () => {
  const expected = `For want of a nail the shoe was lost.\nFor want of a shoe the horse was lost.\nFor want of a horse the rider was lost.\nFor want of a rider the message was lost.\nFor want of a message the battle was lost.\nFor want of a battle the kingdom was lost.\nAnd all for the want of a nail.`
  equalString(proverb('nail', 'shoe', 'horse', 'rider', 'message', 'battle', 'kingdom'), expected)
})

runCase("Proverb > proverb is the same each time", () => {
  equalString(proverb('nail', 'shoe'), proverb('nail', 'shoe'))
})

console.log(`${passed} passed, ${failed} failed`)
