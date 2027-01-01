import { degreesOfSeparation } from './relative-distance.ts'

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

runCase("RelativeDistance > Direct parent-child relation", () => {
  const familyTree: Record<string, string[]> = {
    Vera: ['Tomoko'],
    Tomoko: ['Aditi'],
  }
  const actual = degreesOfSeparation(familyTree, 'Vera', 'Tomoko')
  equalNumber(actual, 1)
})

runCase("RelativeDistance > Sibling relationship", () => {
  const familyTree: Record<string, string[]> = {
    Dalia: ['Olga', 'Yassin'],
  }
  const actual = degreesOfSeparation(familyTree, 'Olga', 'Yassin')
  equalNumber(actual, 1)
})

runCase("RelativeDistance > Two degrees of separation, grandchild", () => {
  const familyTree: Record<string, string[]> = {
    Khadija: ['Mateo'],
    Mateo: ['Rami'],
  }
  const actual = degreesOfSeparation(familyTree, 'Khadija', 'Rami')
  equalNumber(actual, 2)
})

runCase("RelativeDistance > Unrelated individuals", () => {
  const familyTree: Record<string, string[]> = {
    Priya: ['Rami'],
    Kaito: ['Elif'],
  }
  const actual = degreesOfSeparation(familyTree, 'Priya', 'Kaito')
  equalNumber(actual, -1)
})

runCase("RelativeDistance > Complex graph, cousins", () => {
  const familyTree: Record<string, string[]> = {
    Aiko: ['Bao', 'Carlos'],
    Bao: ['Dalia', 'Elias'],
    Carlos: ['Fatima', 'Gustavo'],
    Dalia: ['Hassan', 'Isla'],
    Elias: ['Javier'],
    Fatima: ['Khadija', 'Liam'],
    Gustavo: ['Mina'],
    Hassan: ['Noah', 'Olga'],
    Isla: ['Pedro'],
    Javier: ['Quynh', 'Ravi'],
    Khadija: ['Sofia'],
    Liam: ['Tariq', 'Uma'],
    Mina: ['Viktor', 'Wang'],
    Noah: ['Xiomara'],
    Olga: ['Yuki'],
    Pedro: ['Zane', 'Aditi'],
    Quynh: ['Boris'],
    Ravi: ['Celine'],
    Sofia: ['Diego', 'Elif'],
    Tariq: ['Farah'],
    Uma: ['Giorgio'],
    Viktor: ['Hana', 'Ian'],
    Wang: ['Jing'],
    Xiomara: ['Kaito'],
    Yuki: ['Leila'],
    Zane: ['Mateo'],
    Aditi: ['Nia'],
    Boris: ['Oscar'],
    Celine: ['Priya'],
    Diego: ['Qi'],
    Elif: ['Rami'],
    Farah: ['Sven'],
    Giorgio: ['Tomoko'],
    Hana: ['Umar'],
    Ian: ['Vera'],
    Jing: ['Wyatt'],
    Kaito: ['Xia'],
    Leila: ['Yassin'],
    Mateo: ['Zara'],
    Nia: ['Antonio'],
    Oscar: ['Bianca'],
    Priya: ['Cai'],
    Qi: ['Dimitri'],
    Rami: ['Ewa'],
    Sven: ['Fabio'],
    Tomoko: ['Gabriela'],
    Umar: ['Helena'],
    Vera: ['Igor'],
    Wyatt: ['Jun'],
    Xia: ['Kim'],
    Yassin: ['Lucia'],
    Zara: ['Mohammed'],
  }
  const actual = degreesOfSeparation(familyTree, 'Dimitri', 'Fabio')
  equalNumber(actual, 9)
})

runCase("RelativeDistance > Complex graph, no shortcut, far removed nephew", () => {
  const familyTree: Record<string, string[]> = {
    Mina: ['Viktor', 'Wang'],
    Olga: ['Yuki'],
    Javier: ['Quynh', 'Ravi'],
    Tariq: ['Farah'],
    Viktor: ['Hana', 'Ian'],
    Diego: ['Qi'],
    Carlos: ['Fatima', 'Gustavo'],
    Hana: ['Umar'],
    Jing: ['Wyatt'],
    Sven: ['Fabio'],
    Zane: ['Mateo'],
    Isla: ['Pedro'],
    Quynh: ['Boris'],
    Kaito: ['Xia'],
    Liam: ['Tariq', 'Uma'],
    Priya: ['Cai'],
    Qi: ['Dimitri'],
    Wang: ['Jing'],
    Yuki: ['Leila'],
    Xia: ['Kim'],
    Pedro: ['Zane', 'Aditi'],
    Uma: ['Giorgio'],
    Giorgio: ['Tomoko'],
    Gustavo: ['Mina'],
    Sofia: ['Diego', 'Elif'],
    Leila: ['Yassin'],
    Umar: ['Helena'],
    Aiko: ['Bao', 'Carlos'],
    Fatima: ['Khadija', 'Liam'],
    Oscar: ['Bianca'],
    Wyatt: ['Jun'],
    Ian: ['Vera'],
    Mateo: ['Zara'],
    Noah: ['Xiomara'],
    Celine: ['Priya'],
    Xiomara: ['Kaito'],
    Bao: ['Dalia', 'Elias'],
    Elif: ['Rami'],
    Farah: ['Sven'],
    Aditi: ['Nia'],
    Vera: ['Igor'],
    Boris: ['Oscar'],
    Khadija: ['Sofia'],
    Zara: ['Mohammed'],
    Dalia: ['Hassan', 'Isla'],
    Ravi: ['Celine'],
    Yassin: ['Lucia'],
    Elias: ['Javier'],
    Nia: ['Antonio'],
    Rami: ['Ewa'],
    Hassan: ['Noah', 'Olga'],
    Tomoko: ['Gabriela'],
  }
  const actual = degreesOfSeparation(familyTree, 'Lucia', 'Jun')
  equalNumber(actual, 14)
})

runCase("RelativeDistance > Complex graph, some shortcuts, cross-down and cross-up, cousins several times removed", () => {
  const familyTree: Record<string, string[]> = {
    Mina: ['Viktor', 'Wang'],
    Olga: ['Yuki'],
    Javier: ['Quynh', 'Ravi'],
    Tariq: ['Farah'],
    Viktor: ['Hana', 'Ian'],
    Diego: ['Qi'],
    Carlos: ['Fatima', 'Gustavo'],
    Hana: ['Umar'],
    Jing: ['Wyatt'],
    Sven: ['Fabio'],
    Zane: ['Mateo'],
    Isla: ['Pedro'],
    Quynh: ['Boris'],
    Kaito: ['Xia'],
    Liam: ['Tariq', 'Uma'],
    Priya: ['Cai'],
    Qi: ['Dimitri'],
    Wang: ['Jing'],
    Yuki: ['Leila'],
    Xia: ['Kim'],
    Pedro: ['Zane', 'Aditi'],
    Uma: ['Giorgio'],
    Giorgio: ['Tomoko'],
    Gustavo: ['Mina'],
    Sofia: ['Diego', 'Elif'],
    Leila: ['Yassin'],
    Umar: ['Helena'],
    Aiko: ['Bao', 'Carlos'],
    Fatima: ['Khadija', 'Liam'],
    Oscar: ['Bianca'],
    Wyatt: ['Jun'],
    Ian: ['Vera'],
    Mateo: ['Zara'],
    Noah: ['Xiomara'],
    Celine: ['Priya'],
    Xiomara: ['Kaito'],
    Bao: ['Dalia'],
    Elif: ['Rami'],
    Farah: ['Sven'],
    Aditi: ['Nia'],
    Vera: ['Igor'],
    Boris: ['Oscar'],
    Khadija: ['Sofia'],
    Zara: ['Mohammed'],
    Dalia: ['Hassan', 'Isla'],
    Ravi: ['Celine'],
    Yassin: ['Lucia'],
    Nia: ['Antonio'],
    Rami: ['Ewa'],
    Hassan: ['Noah', 'Olga'],
    Tomoko: ['Gabriela'],
  }
  const actual = degreesOfSeparation(familyTree, 'Wyatt', 'Xia')
  equalNumber(actual, 12)
})

console.log(`${passed} passed, ${failed} failed`)
