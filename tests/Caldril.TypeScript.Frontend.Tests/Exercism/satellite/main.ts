import { treeFromTraversals, type Tree } from './satellite.ts'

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

function equalTree(actual: Tree | undefined, expected: Tree | undefined): void {
  if (actual === undefined || expected === undefined) {
    if (actual !== expected) throw new Error('child presence differs')
    return
  }
  equalString(actual.v, expected.v)
  equalTree(actual.l, expected.l)
  equalTree(actual.r, expected.r)
}

runCase("Satellite > Empty tree", () => {
  const preorder: string[] = []
  const inorder: string[] = []
  equalTree(treeFromTraversals(preorder, inorder), {})
})

runCase("Satellite > Tree with one item", () => {
  const preorder = ['a']
  const inorder = ['a']
  const expected: Tree = { v: 'a', l: {}, r: {} }
  equalTree(treeFromTraversals(preorder, inorder), expected)
})

runCase("Satellite > Tree with many items", () => {
  const preorder = ['a', 'i', 'x', 'f', 'r']
  const inorder = ['i', 'a', 'f', 'x', 'r']
  const expected: Tree = {
    v: 'a',
    l: { v: 'i', l: {}, r: {} },
    r: {
      v: 'x',
      l: { v: 'f', l: {}, r: {} },
      r: { v: 'r', l: {}, r: {} },
    },
  }
  equalTree(treeFromTraversals(preorder, inorder), expected)
})

runCase("Satellite > Reject traversals of different length", () => {
  const preorder = ['a', 'b']
  const inorder = ['b', 'a', 'r']
  throwsMessage(() => { treeFromTraversals(preorder, inorder) }, 'traversals must have the same length', false)
})

runCase("Satellite > Reject inconsistent traversals of same length", () => {
  const preorder = ['x', 'y', 'z']
  const inorder = ['a', 'b', 'c']
  throwsMessage(() => { treeFromTraversals(preorder, inorder) }, 'traversals must have the same elements', false)
})

runCase("Satellite > Reject traversals with repeated items", () => {
  const preorder = ['a', 'b', 'a']
  const inorder = ['b', 'a', 'a']
  throwsMessage(() => { treeFromTraversals(preorder, inorder) }, 'traversals must contain unique items', false)
})

runCase("Satellite > A degenerate binary tree", () => {
  const preorder = ['a', 'b', 'c', 'd']
  const inorder = ['d', 'c', 'b', 'a']
  const expected: Tree = {
    v: 'a',
    l: {
      v: 'b',
      l: {
        v: 'c',
        l: { v: 'd', l: {}, r: {} },
        r: {},
      },
      r: {},
    },
    r: {},
  }
  equalTree(treeFromTraversals(preorder, inorder), expected)
})

runCase("Satellite > Another degenerate binary tree", () => {
  const preorder = ['a', 'b', 'c', 'd']
  const inorder = ['a', 'b', 'c', 'd']
  const expected: Tree = {
    v: 'a',
    l: {},
    r: {
      v: 'b',
      l: {},
      r: {
        v: 'c',
        l: {},
        r: { v: 'd', l: {}, r: {} },
      },
    },
  }
  equalTree(treeFromTraversals(preorder, inorder), expected)
})

runCase("Satellite > Tree with many more items", () => {
  const preorder = ['a', 'b', 'd', 'g', 'h', 'c', 'e', 'f', 'i']
  const inorder = ['g', 'd', 'h', 'b', 'a', 'e', 'c', 'i', 'f']
  const expected: Tree = {
    v: 'a',
    l: {
      v: 'b',
      l: {
        v: 'd',
        l: { v: 'g', l: {}, r: {} },
        r: { v: 'h', l: {}, r: {} },
      },
      r: {},
    },
    r: {
      v: 'c',
      l: { v: 'e', l: {}, r: {} },
      r: {
        v: 'f',
        l: { v: 'i', l: {}, r: {} },
        r: {},
      },
    },
  }
  equalTree(treeFromTraversals(preorder, inorder), expected)
})

console.log(`${passed} passed, ${failed} failed`)
