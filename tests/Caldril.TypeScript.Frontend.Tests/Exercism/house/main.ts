import { verse, verses } from './house.ts'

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

runCase("House > verse one - the house that jack built", () => {
  const lyrics = ['This is the house that Jack built.']
  equalStrings(verse(1), lyrics)
})

runCase("House > verse two - the malt that lay", () => {
  const lyrics = [
    'This is the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verse(2), lyrics)
})

runCase("House > verse three - the rat that ate", () => {
  const lyrics = [
    'This is the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verse(3), lyrics)
})

runCase("House > verse four - the cat that killed", () => {
  const lyrics = [
    'This is the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verse(4), lyrics)
})

runCase("House > verse five - the dog that worried", () => {
  const lyrics = [
    'This is the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verse(5), lyrics)
})

runCase("House > verse six - the cow with the crumpled horn", () => {
  const lyrics = [
    'This is the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verse(6), lyrics)
})

runCase("House > verse seven - the maiden all forlorn", () => {
  const lyrics = [
    'This is the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verse(7), lyrics)
})

runCase("House > verse eight - the man all tattered and torn", () => {
  const lyrics = [
    'This is the man all tattered and torn',
    'that kissed the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verse(8), lyrics)
})

runCase("House > verse nine - the priest all shaven and shorn", () => {
  const lyrics = [
    'This is the priest all shaven and shorn',
    'that married the man all tattered and torn',
    'that kissed the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verse(9), lyrics)
})

runCase("House > verse ten - the rooster that crowed in the morn", () => {
  const lyrics = [
    'This is the rooster that crowed in the morn',
    'that woke the priest all shaven and shorn',
    'that married the man all tattered and torn',
    'that kissed the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verse(10), lyrics)
})

runCase("House > verse eleven - the farmer sowing his corn", () => {
  const lyrics = [
    'This is the farmer sowing his corn',
    'that kept the rooster that crowed in the morn',
    'that woke the priest all shaven and shorn',
    'that married the man all tattered and torn',
    'that kissed the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verse(11), lyrics)
})

runCase("House > verse twelve - the horse and the hound and the horn", () => {
  const lyrics = [
    'This is the horse and the hound and the horn',
    'that belonged to the farmer sowing his corn',
    'that kept the rooster that crowed in the morn',
    'that woke the priest all shaven and shorn',
    'that married the man all tattered and torn',
    'that kissed the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verse(12), lyrics)
})

runCase("House > multiple verses", () => {
  const startVerse = 4
  const endVerse = 8
  const lyrics = [
    'This is the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the man all tattered and torn',
    'that kissed the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verses(startVerse, endVerse), lyrics)
})

runCase("House > full rhyme", () => {
  const startVerse = 1
  const endVerse = 12
  const lyrics = [
    'This is the house that Jack built.',
    '',
    'This is the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the man all tattered and torn',
    'that kissed the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the priest all shaven and shorn',
    'that married the man all tattered and torn',
    'that kissed the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the rooster that crowed in the morn',
    'that woke the priest all shaven and shorn',
    'that married the man all tattered and torn',
    'that kissed the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the farmer sowing his corn',
    'that kept the rooster that crowed in the morn',
    'that woke the priest all shaven and shorn',
    'that married the man all tattered and torn',
    'that kissed the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
    '',
    'This is the horse and the hound and the horn',
    'that belonged to the farmer sowing his corn',
    'that kept the rooster that crowed in the morn',
    'that woke the priest all shaven and shorn',
    'that married the man all tattered and torn',
    'that kissed the maiden all forlorn',
    'that milked the cow with the crumpled horn',
    'that tossed the dog',
    'that worried the cat',
    'that killed the rat',
    'that ate the malt',
    'that lay in the house that Jack built.',
  ]
  equalStrings(verses(startVerse, endVerse), lyrics)
})

console.log(`${passed} passed, ${failed} failed`)
