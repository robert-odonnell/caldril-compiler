import { DnDCharacter } from './dnd-character.ts'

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

function check(condition: boolean, detail: string): void {
  if (!condition) throw new Error(detail)
}

function equalBoolean(actual: boolean, expected: boolean): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("Ability modifier > Ability modifier for score 3 is -4", () => {
  equalNumber(DnDCharacter.getModifierFor(3), -4)
})

runCase("Ability modifier > Ability modifier for score 4 is -3", () => {
  equalNumber(DnDCharacter.getModifierFor(4), -3)
})

runCase("Ability modifier > Ability modifier for score 5 is -3", () => {
  equalNumber(DnDCharacter.getModifierFor(5), -3)
})

runCase("Ability modifier > Ability modifier for score 6 is -2", () => {
  equalNumber(DnDCharacter.getModifierFor(6), -2)
})

runCase("Ability modifier > Ability modifier for score 7 is -2", () => {
  equalNumber(DnDCharacter.getModifierFor(7), -2)
})

runCase("Ability modifier > Ability modifier for score 8 is -1", () => {
  equalNumber(DnDCharacter.getModifierFor(8), -1)
})

runCase("Ability modifier > Ability modifier for score 9 is -1", () => {
  equalNumber(DnDCharacter.getModifierFor(9), -1)
})

runCase("Ability modifier > Ability modifier for score 10 is 0", () => {
  equalNumber(DnDCharacter.getModifierFor(10), 0)
})

runCase("Ability modifier > Ability modifier for score 11 is 0", () => {
  equalNumber(DnDCharacter.getModifierFor(11), 0)
})

runCase("Ability modifier > Ability modifier for score 12 is 1", () => {
  equalNumber(DnDCharacter.getModifierFor(12), 1)
})

runCase("Ability modifier > Ability modifier for score 13 is 1", () => {
  equalNumber(DnDCharacter.getModifierFor(13), 1)
})

runCase("Ability modifier > Ability modifier for score 14 is 2", () => {
  equalNumber(DnDCharacter.getModifierFor(14), 2)
})

runCase("Ability modifier > Ability modifier for score 15 is 2", () => {
  equalNumber(DnDCharacter.getModifierFor(15), 2)
})

runCase("Ability modifier > Ability modifier for score 16 is 3", () => {
  equalNumber(DnDCharacter.getModifierFor(16), 3)
})

runCase("Ability modifier > Ability modifier for score 17 is 3", () => {
  equalNumber(DnDCharacter.getModifierFor(17), 3)
})

runCase("Ability modifier > Ability modifier for score 18 is 4", () => {
  equalNumber(DnDCharacter.getModifierFor(18), 4)
})

runCase("Ability generator > Random ability is within range", () => {
  const abilityScore = DnDCharacter.generateAbilityScore()
  check(abilityScore >= 3, "expected abilityScore >= 3")
  check(abilityScore <= 18, "expected abilityScore <= 18")
})

runCase("Character creation > Random character is valid - hitpoints", () => {
  const character = new DnDCharacter()

  equalNumber(character.hitpoints, 10 + DnDCharacter.getModifierFor(character.constitution))
})

runCase("Character creation > Random character is valid - strength", () => {
  const character = new DnDCharacter()

  check(character.strength >= 3, "expected character.strength >= 3")
  check(character.strength <= 18, "expected character.strength <= 18")
})

runCase("Character creation > Random character is valid - dexterity", () => {
  const character = new DnDCharacter()

  check(character.dexterity >= 3, "expected character.dexterity >= 3")
  check(character.dexterity <= 18, "expected character.dexterity <= 18")
})

runCase("Character creation > Random character is valid - constitution", () => {
  const character = new DnDCharacter()

  check(character.constitution >= 3, "expected character.constitution >= 3")
  check(character.constitution <= 18, "expected character.constitution <= 18")
})

runCase("Character creation > Random character is valid - intelligence", () => {
  const character = new DnDCharacter()

  check(character.intelligence >= 3, "expected character.intelligence >= 3")
  check(character.intelligence <= 18, "expected character.intelligence <= 18")
})

runCase("Character creation > Random character is valid - wisdom", () => {
  const character = new DnDCharacter()

  check(character.wisdom >= 3, "expected character.wisdom >= 3")
  check(character.wisdom <= 18, "expected character.wisdom <= 18")
})

runCase("Character creation > Random character is valid - charisma", () => {
  const character = new DnDCharacter()

  check(character.charisma >= 3, "expected character.charisma >= 3")
  check(character.charisma <= 18, "expected character.charisma <= 18")
})

runCase("Character creation > Each ability is only calculated once", () => {
  const character = new DnDCharacter()

  equalBoolean(character.strength === character.strength, true)
})

console.log(`${passed} passed, ${failed} failed`)
