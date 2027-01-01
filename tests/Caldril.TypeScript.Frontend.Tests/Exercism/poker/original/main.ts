import { bestHands } from './poker.ts'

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
    if (actual[i] !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${actual[i]}`)
  }
}

runCase("Poker > single hand always wins", () => {
  equalStrings(bestHands(['4S 5S 7H 8D JC']), ['4S 5S 7H 8D JC'])
})

runCase("Poker > highest card out of all hands wins", () => {
  equalStrings(bestHands(['4D 5S 6S 8D 3C', '2S 4C 7S 9H 10H', '3S 4S 5D 6H JH']), ['3S 4S 5D 6H JH'])
})

runCase("Poker > a tie has multiple winners", () => {
  equalStrings(bestHands([
      '4D 5S 6S 8D 3C',
      '2S 4C 7S 9H 10H',
      '3S 4S 5D 6H JH',
      '3H 4H 5C 6C JD',
    ]), ['3S 4S 5D 6H JH', '3H 4H 5C 6C JD'])
})

runCase("Poker > multiple hands with the same high cards, tie compares next highest ranked, down to last card", () => {
  equalStrings(bestHands(['3S 5H 6S 8D 7H', '2S 5D 6D 8C 7S']), [
    '3S 5H 6S 8D 7H',
  ])
})

runCase("Poker > winning high card hand also has the lowest card", () => {
  equalStrings(bestHands(['2S 5H 6S 8D 7H', '3S 4D 6D 8C 7S']), [
    '2S 5H 6S 8D 7H',
  ])
})

runCase("Poker > one pair beats high card", () => {
  equalStrings(bestHands(['4S 5H 6C 8D KH', '2S 4H 6S 4D JH']), [
    '2S 4H 6S 4D JH',
  ])
})

runCase("Poker > highest pair wins", () => {
  equalStrings(bestHands(['4S 2H 6S 2D JH', '2S 4H 6C 4D JD']), [
    '2S 4H 6C 4D JD',
  ])
})

runCase("Poker > both hands have the same pair, high card wins", () => {
  equalStrings(bestHands(['4H 4S AH JC 3D', '4C 4D AS 5D 6C']), [
    '4H 4S AH JC 3D',
  ])
})

runCase("Poker > two pairs beats one pair", () => {
  equalStrings(bestHands(['2S 8H 6S 8D JH', '4S 5H 4C 8C 5C']), [
    '4S 5H 4C 8C 5C',
  ])
})

runCase("Poker > both hands have two pairs, highest ranked pair wins", () => {
  equalStrings(bestHands(['2S 8H 2D 8D 3H', '4S 5H 4C 8S 5D']), [
    '2S 8H 2D 8D 3H',
  ])
})

runCase("Poker > both hands have two pairs, with the same highest ranked pair, tie goes to low pair", () => {
  equalStrings(bestHands(['2S QS 2C QD JH', 'JD QH JS 8D QC']), [
    'JD QH JS 8D QC',
  ])
})

runCase("Poker > both hands have two identically ranked pairs, tie goes to remaining card (kicker)", () => {
  equalStrings(bestHands(['JD QH JS 8D QC', 'JS QS JC 2D QD']), [
    'JD QH JS 8D QC',
  ])
})

runCase("Poker > both hands have two pairs that add to the same value, win goes to highest pair", () => {
  equalStrings(bestHands(['6S 6H 3S 3H AS', '7H 7S 2H 2S AC']), [
    '7H 7S 2H 2S AC',
  ])
})

runCase("Poker > two pairs first ranked by largest pair", () => {
  equalStrings(bestHands(['5C 2S 5S 4H 4C', '6S 2S 6H 7C 2C']), [
    '6S 2S 6H 7C 2C',
  ])
})

runCase("Poker > three of a kind beats two pair", () => {
  equalStrings(bestHands(['2S 8H 2H 8D JH', '4S 5H 4C 8S 4H']), [
    '4S 5H 4C 8S 4H',
  ])
})

runCase("Poker > both hands have three of a kind, tie goes to highest ranked triplet", () => {
  equalStrings(bestHands(['2S 2H 2C 8D JH', '4S AH AS 8C AD']), [
    '4S AH AS 8C AD',
  ])
})

runCase("Poker > with multiple decks, two players can have same three of a kind, ties go to highest remaining cards", () => {
  equalStrings(bestHands(['5S AH AS 7C AD', '4S AH AS 8C AD']), [
    '4S AH AS 8C AD',
  ])
})

runCase("Poker > a straight beats three of a kind", () => {
  equalStrings(bestHands(['4S 5H 4C 8D 4H', '3S 4D 2S 6D 5C']), [
    '3S 4D 2S 6D 5C',
  ])
})

runCase("Poker > aces can end a straight (10 J Q K A)", () => {
  equalStrings(bestHands(['4S 5H 4C 8D 4H', '10D JH QS KD AC']), [
    '10D JH QS KD AC',
  ])
})

runCase("Poker > aces can start a straight (A 2 3 4 5)", () => {
  equalStrings(bestHands(['4S 5H 4C 8D 4H', '4D AH 3S 2D 5C']), [
    '4D AH 3S 2D 5C',
  ])
})

runCase("Poker > aces cannot be in the middle of a straight (Q K A 2 3)", () => {
  equalStrings(bestHands(['2C 3D 7H 5H 2S', 'QS KH AC 2D 3S']), [
    '2C 3D 7H 5H 2S',
  ])
})

runCase("Poker > both hands with a straight, tie goes to highest ranked card", () => {
  equalStrings(bestHands(['4S 6C 7S 8D 5H', '5S 7H 8S 9D 6H']), [
    '5S 7H 8S 9D 6H',
  ])
})

runCase("Poker > even though an ace is usually high, a 5-high straight is the lowest-scoring straight", () => {
  equalStrings(bestHands(['2H 3C 4D 5D 6H', '4S AH 3S 2D 5H']), [
    '2H 3C 4D 5D 6H',
  ])
})

runCase("Poker > flush beats a straight", () => {
  equalStrings(bestHands(['4C 6H 7D 8D 5H', '2S 4S 5S 6S 7S']), [
    '2S 4S 5S 6S 7S',
  ])
})

runCase("Poker > both hands have a flush, tie goes to high card, down to the last one if necessary", () => {
  equalStrings(bestHands(['2H 7H 8H 9H 6H', '3S 5S 6S 7S 8S']), [
    '2H 7H 8H 9H 6H',
  ])
})

runCase("Poker > full house beats a flush", () => {
  equalStrings(bestHands(['3H 6H 7H 8H 5H', '4S 5H 4C 5D 4H']), [
    '4S 5H 4C 5D 4H',
  ])
})

runCase("Poker > both hands have a full house, tie goes to highest-ranked triplet", () => {
  equalStrings(bestHands(['4H 4S 4D 9S 9D', '5H 5S 5D 8S 8D']), [
    '5H 5S 5D 8S 8D',
  ])
})

runCase("Poker > with multiple decks, both hands have a full house with the same triplet, tie goes to the pair", () => {
  equalStrings(bestHands(['5H 5S 5D 9S 9D', '5H 5S 5D 8S 8D']), [
    '5H 5S 5D 9S 9D',
  ])
})

runCase("Poker > four of a kind beats a full house", () => {
  equalStrings(bestHands(['4S 5H 4D 5D 4H', '3S 3H 2S 3D 3C']), [
    '3S 3H 2S 3D 3C',
  ])
})

runCase("Poker > both hands have four of a kind, tie goes to high quad", () => {
  equalStrings(bestHands(['2S 2H 2C 8D 2D', '4S 5H 5S 5D 5C']), [
    '4S 5H 5S 5D 5C',
  ])
})

runCase("Poker > with multiple decks, both hands with identical four of a kind, tie determined by kicker", () => {
  equalStrings(bestHands(['3S 3H 2S 3D 3C', '3S 3H 4S 3D 3C']), [
    '3S 3H 4S 3D 3C',
  ])
})

runCase("Poker > straight flush beats four of a kind", () => {
  equalStrings(bestHands(['4S 5H 5S 5D 5C', '7S 8S 9S 6S 10S']), [
    '7S 8S 9S 6S 10S',
  ])
})

runCase("Poker > aces can end a straight flush (10 J Q K A)", () => {
  equalStrings(bestHands(['KC AH AS AD AC', '10C JC QC KC AC']), [
    '10C JC QC KC AC',
  ])
})

runCase("Poker > aces can start a straight flush (A 2 3 4 5)", () => {
  equalStrings(bestHands(['KS AH AS AD AC', '4H AH 3H 2H 5H']), [
    '4H AH 3H 2H 5H',
  ])
})

runCase("Poker > aces cannot be in the middle of a straight flush (Q K A 2 3)", () => {
  equalStrings(bestHands(['2C AC QC 10C KC', 'QH KH AH 2H 3H']), [
    '2C AC QC 10C KC',
  ])
})

runCase("Poker > both hands have a straight flush, tie goes to highest-ranked card", () => {
  equalStrings(bestHands(['4H 6H 7H 8H 5H', '5S 7S 8S 9S 6S']), [
    '5S 7S 8S 9S 6S',
  ])
})

runCase("Poker > even though an ace is usually high, a 5-high straight flush is the lowest-scoring straight flush", () => {
  equalStrings(bestHands(['2H 3H 4H 5H 6H', '4D AD 3D 2D 5D']), [
    '2H 3H 4H 5H 6H',
  ])
})

console.log(`${passed} passed, ${failed} failed`)
