import { hey } from './bob.ts'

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

runCase("Bob > stating something", () => {
  const result = hey('Tom-ay-to, tom-aaaah-to.')
  equalString(result, 'Whatever.')
})

runCase("Bob > shouting", () => {
  const result = hey('WATCH OUT!')
  equalString(result, 'Whoa, chill out!')
})

runCase("Bob > shouting gibberish", () => {
  const result = hey('FCECDFCAAB')
  equalString(result, 'Whoa, chill out!')
})

runCase("Bob > asking a question", () => {
  const result = hey('Does this cryogenic chamber make me look fat?')
  equalString(result, 'Sure.')
})

runCase("Bob > asking a numeric question", () => {
  const result = hey('You are, what, like 15?')
  equalString(result, 'Sure.')
})

runCase("Bob > asking gibberish", () => {
  const result = hey('fffbbcbeab?')
  equalString(result, 'Sure.')
})

runCase("Bob > talking forcefully", () => {
  const result = hey("Let's go make out behind the gym!")
  equalString(result, 'Whatever.')
})

runCase("Bob > using acronyms in regular speech", () => {
  const result = hey("It's OK if you don't want to go to the DMV.")
  equalString(result, 'Whatever.')
})

runCase("Bob > forceful question", () => {
  const result = hey('WHAT THE HELL WERE YOU THINKING?')
  equalString(result, "Calm down, I know what I'm doing!")
})

runCase("Bob > shouting numbers", () => {
  const result = hey('1, 2, 3 GO!')
  equalString(result, 'Whoa, chill out!')
})

runCase("Bob > no letters", () => {
  const result = hey('1, 2, 3')
  equalString(result, 'Whatever.')
})

runCase("Bob > question with no letters", () => {
  const result = hey('4?')
  equalString(result, 'Sure.')
})

runCase("Bob > shouting with special characters", () => {
  const result = hey('ZOMG THE %^*@#$(*^ ZOMBIES ARE COMING!!11!!1!')
  equalString(result, 'Whoa, chill out!')
})

runCase("Bob > shouting with no exclamation mark", () => {
  const result = hey('I HATE THE DMV')
  equalString(result, 'Whoa, chill out!')
})

runCase("Bob > statement containing question mark", () => {
  const result = hey('Ending with ? means a question.')
  equalString(result, 'Whatever.')
})

runCase("Bob > prattling on", () => {
  const result = hey('Wait! Hang on.  Are you going to be OK?')
  equalString(result, 'Sure.')
})

runCase("Bob > silence", () => {
  const result = hey('')
  equalString(result, 'Fine. Be that way!')
})

runCase("Bob > prolonged silence", () => {
  const result = hey('   ')
  equalString(result, 'Fine. Be that way!')
})

runCase("Bob > alternate silence", () => {
  const result = hey('\t\t\t\t\t\t\t\t\t\t')
  equalString(result, 'Fine. Be that way!')
})

runCase("Bob > multiple line question", () => {
  const result = hey('\nDoes this cryogenic chamber make me look fat?\nNo.')
  equalString(result, 'Whatever.')
})

runCase("Bob > starting with whitespace", () => {
  const result = hey('         hmmmmmmm...')
  equalString(result, 'Whatever.')
})

runCase("Bob > ending with whitespace", () => {
  const result = hey('Okay if like my  spacebar  quite a bit?   ')
  equalString(result, 'Sure.')
})

runCase("Bob > other whitespace", () => {
  const result = hey('\n\r \t')
  equalString(result, 'Fine. Be that way!')
})

runCase("Bob > non-question ending with whitespace", () => {
  const result = hey('This is a statement ending with whitespace      ')
  equalString(result, 'Whatever.')
})

console.log(`${passed} passed, ${failed} failed`)
