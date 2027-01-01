import { toRoman } from './roman-numerals.ts'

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

runCase("toRoman() > converts 1", () => {
  equalString(toRoman(1), 'I')
})

runCase("toRoman() > converts 2", () => {
  equalString(toRoman(2), 'II')
})

runCase("toRoman() > converts 3", () => {
  equalString(toRoman(3), 'III')
})

runCase("toRoman() > converts 4", () => {
  equalString(toRoman(4), 'IV')
})

runCase("toRoman() > converts 5", () => {
  equalString(toRoman(5), 'V')
})

runCase("toRoman() > converts 6", () => {
  equalString(toRoman(6), 'VI')
})

runCase("toRoman() > converts 9", () => {
  equalString(toRoman(9), 'IX')
})

runCase("toRoman() > converts 16", () => {
  equalString(toRoman(16), 'XVI')
})

runCase("toRoman() > converts 27", () => {
  equalString(toRoman(27), 'XXVII')
})

runCase("toRoman() > converts 48", () => {
  equalString(toRoman(48), 'XLVIII')
})

runCase("toRoman() > converts 49", () => {
  equalString(toRoman(49), 'XLIX')
})

runCase("toRoman() > converts 59", () => {
  equalString(toRoman(59), 'LIX')
})

runCase("toRoman() > converts 66", () => {
  equalString(toRoman(66), 'LXVI')
})

runCase("toRoman() > converts 93", () => {
  equalString(toRoman(93), 'XCIII')
})

runCase("toRoman() > converts 141", () => {
  equalString(toRoman(141), 'CXLI')
})

runCase("toRoman() > converts 163", () => {
  equalString(toRoman(163), 'CLXIII')
})

runCase("toRoman() > converts 166", () => {
  equalString(toRoman(166), 'CLXVI')
})

runCase("toRoman() > converts 402", () => {
  equalString(toRoman(402), 'CDII')
})

runCase("toRoman() > converts 575", () => {
  equalString(toRoman(575), 'DLXXV')
})

runCase("toRoman() > converts 666", () => {
  equalString(toRoman(666), 'DCLXVI')
})

runCase("toRoman() > converts 911", () => {
  equalString(toRoman(911), 'CMXI')
})

runCase("toRoman() > converts 1024", () => {
  equalString(toRoman(1024), 'MXXIV')
})

runCase("toRoman() > converts 1666", () => {
  equalString(toRoman(1666), 'MDCLXVI')
})

runCase("toRoman() > converts 3000", () => {
  equalString(toRoman(3000), 'MMM')
})

runCase("toRoman() > converts 3001", () => {
  equalString(toRoman(3001), 'MMMI')
})

runCase("toRoman() > converts 3888", () => {
  equalString(toRoman(3888), 'MMMDCCCLXXXVIII')
})

runCase("toRoman() > converts 3999", () => {
  equalString(toRoman(3999), 'MMMCMXCIX')
})

console.log(`${passed} passed, ${failed} failed`)
