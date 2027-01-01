import { transpose } from './transpose.ts'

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

runCase("Transpose > empty string", () => {
  const expected: string[] = []
  equalStrings(transpose([]), expected)
})

runCase("Transpose > two characters in a row", () => {
  const expected = ['A', '1']
  equalStrings(transpose(['A1']), expected)
})

runCase("Transpose > two characters in a column", () => {
  const expected = ['A1']
  equalStrings(transpose(['A', '1']), expected)
})

runCase("Transpose > simple", () => {
  const expected = ['A1', 'B2', 'C3']
  equalStrings(transpose(['ABC', '123']), expected)
})

runCase("Transpose > single line", () => {
  const expected = [
    'S',
    'i',
    'n',
    'g',
    'l',
    'e',
    ' ',
    'l',
    'i',
    'n',
    'e',
    '.',
  ]
  equalStrings(transpose(['Single line.']), expected)
})

runCase("Transpose > first line longer than second line", () => {
  const expected = [
    'TT',
    'hh',
    'ee',
    '  ',
    'ff',
    'oi',
    'uf',
    'rt',
    'th',
    'h ',
    ' l',
    'li',
    'in',
    'ne',
    'e.',
    '.',
  ]
  equalStrings(transpose(['The fourth line.', 'The fifth line.']), expected)
})

runCase("Transpose > second line longer than first line", () => {
  const expected = [
    'TT',
    'hh',
    'ee',
    '  ',
    'fs',
    'ie',
    'rc',
    'so',
    'tn',
    ' d',
    'l ',
    'il',
    'ni',
    'en',
    '.e',
    ' .',
  ]
  equalStrings(transpose(['The first line.', 'The second line.']), expected)
})

runCase("Transpose > square", () => {
  const expected = ['HEART', 'EMBER', 'ABUSE', 'RESIN', 'TREND']
  equalStrings(transpose(['HEART', 'EMBER', 'ABUSE', 'RESIN', 'TREND']), expected)
})

runCase("Transpose > rectangle", () => {
  const expected = [
    'FOBS',
    'RULE',
    'ATOP',
    'CLOT',
    'TIME',
    'UNIT',
    'RENT',
    'EDGE',
  ]
  equalStrings(transpose(['FRACTURE', 'OUTLINED', 'BLOOMING', 'SEPTETTE']), expected)
})

runCase("Transpose > triangle", () => {
  const expected = [
    'TEASER',
    ' EASER',
    '  ASER',
    '   SER',
    '    ER',
    '     R',
  ]
  equalStrings(transpose(['T', 'EE', 'AAA', 'SSSS', 'EEEEE', 'RRRRRR']), expected)
})

runCase("Transpose > jagged triangle", () => {
  const expected = ['123456', '1 3456', '  3456', '  3 56', '    56', '    5']

  equalStrings(transpose(['11', '2', '3333', '444', '555555', '66666']), expected)
})

runCase("Transpose > test many lines", () => {
  const expected = [
    'CIFWFAWDTAWITW',
    'hnrhr hohnhshh',
    'o oeopotedi ea',
    'rfmrmash  cn t',
    '.a e ie fthow ',
    ' ia fr weh,whh',
    'Trnco miae  ie',
    'w ciroitr btcr',
    'oVivtfshfcuhhe',
    ' eeih a uote  ',
    'hrnl sdtln  is',
    'oot ttvh tttfh',
    'un bhaeepihw a',
    'saglernianeoyl',
    'e,ro -trsui ol',
    'h uofcu sarhu ',
    'owddarrdan o m',
    "lhg to'egccuwi",
    'deemasdaeehris',
    'sr als t  ists',
    ",ebk 'phool'h,",
    '  reldi ffd   ',
    'bweso tb  rtpo',
    'oea ileutterau',
    't kcnoorhhnatr',
    "hl isvuyee'fi ",
    ' atv es iisfet',
    'ayoior trr ino',
    'l  lfsoh  ecti',
    'ion   vedpn  l',
    'kuehtteieadoe ',
    'erwaharrar,fas',
    '   nekt te  rh',
    'ismdsehphnnosa',
    'ncuse ra-tau l',
    ' et  tormsural',
    "dniuthwea'g t ",
    'iennwesnr hsts',
    'g,ycoi tkrttet',
    "n ,l r s'a anr",
    "i  ef  'dgcgdi",
    't  aol   eoe,v',
    'y  nei sl,u; e',
    ',  .sf to l   ',
    '     e rv d  t',
    '     ; ie    o',
    '       f, r   ',
    '       e  e  m',
    '       .  m  e',
    '          o  n',
    '          v  d',
    '          e  .',
    '          ,',
  ]
  equalStrings(transpose([
      'Chor. Two households, both alike in dignity,',
      'In fair Verona, where we lay our scene,',
      'From ancient grudge break to new mutiny,',
      'Where civil blood makes civil hands unclean.',
      'From forth the fatal loins of these two foes',
      "A pair of star-cross'd lovers take their life;",
      "Whose misadventur'd piteous overthrows",
      "Doth with their death bury their parents' strife.",
      "The fearful passage of their death-mark'd love,",
      "And the continuance of their parents' rage,",
      "Which, but their children's end, naught could remove,",
      "Is now the two hours' traffic of our stage;",
      'The which if you with patient ears attend,',
      'What here shall miss, our toil shall strive to mend.',
    ]), expected)
})

console.log(`${passed} passed, ${failed} failed`)
