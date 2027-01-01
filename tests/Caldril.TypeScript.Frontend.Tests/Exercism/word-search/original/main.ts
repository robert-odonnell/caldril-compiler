import { WordSearch } from './word-search.ts'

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

function equalBoolean(actual: boolean, expected: boolean): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

function equalNumbers(actual: readonly number[], expected: readonly number[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} numbers, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    if (actual[i] !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${actual[i]}`)
  }
}

type Position = { start: number[]; end: number[] }
type Matches = { [word: string]: Position | undefined }
function equalMatches(actual: Matches, expected: Matches): void {
  if (Object.keys(actual).length !== Object.keys(expected).length) throw new Error('number of search results differs')
  for (const word of Object.keys(expected)) {
    const found = actual[word]
    const wanted = expected[word]
    if (found === undefined || wanted === undefined) {
      if (found !== wanted) throw new Error(`presence of coordinates for ${word} differs`)
    } else {
      equalNumbers(found.start, wanted.start)
      equalNumbers(found.end, wanted.end)
    }
  }
}

runCase("single line grids > should accept an initial game grid", () => {
  const grid = ['jefblpepre']
  const wordSearch = new WordSearch(grid)

  equalBoolean(wordSearch instanceof WordSearch, true)
})

runCase("single line grids > should accept a target search word", () => {
  const grid = ['jefblpepre']
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['glasnost']), { glasnost: undefined })
})

runCase("single line grids > should locate a word written left to right", () => {
  const grid = ['clojurermt']
  const expectedResults: Matches = {
    clojure: {
      start: [1, 1],
      end: [1, 7],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['clojure']), expectedResults)
})

runCase("single line grids > should locate the same word written left to right in a different position", () => {
  const grid = ['mtclojurer']
  const expectedResults: Matches = {
    clojure: {
      start: [1, 3],
      end: [1, 9],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['clojure']), expectedResults)
})

runCase("single line grids > should locate a different left to right word", () => {
  const grid = ['coffeelplx']
  const expectedResults: Matches = {
    coffee: {
      start: [1, 1],
      end: [1, 6],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['coffee']), expectedResults)
})

runCase("single line grids > should locate that different left to right word in a different position", () => {
  const grid = ['xcoffeezlp']
  const expectedResults: Matches = {
    coffee: {
      start: [1, 2],
      end: [1, 7],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['coffee']), expectedResults)
})

runCase("multi line grids > should locate a left to right word in a two line grid", () => {
  const grid = ['jefblpepre', 'clojurermt']

  const expectedResults: Matches = {
    clojure: {
      start: [2, 1],
      end: [2, 7],
    },
  }

  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['clojure']), expectedResults)
})

runCase("multi line grids > should locate a left to right word in a different position in a two line grid", () => {
  const grid = ['jefblpepre', 'tclojurerm']
  const expectedResults: Matches = {
    clojure: {
      start: [2, 2],
      end: [2, 8],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['clojure']), expectedResults)
})

runCase("multi line grids > should locate a left to right word in a three line grid", () => {
  const grid = ['camdcimgtc', 'jefblpepre', 'clojurermt']
  const expectedResults: Matches = {
    clojure: {
      start: [3, 1],
      end: [3, 7],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['clojure']), expectedResults)
})

runCase("multi line grids > should locate a left to right word in a ten line grid", () => {
  const grid = [
    'jefblpepre',
    'camdcimgtc',
    'oivokprjsm',
    'pbwasqroua',
    'rixilelhrs',
    'wolcqlirpc',
    'screeaumgr',
    'alxhpburyi',
    'jalaycalmp',
    'clojurermt',
  ]

  const expectedResults: Matches = {
    clojure: {
      start: [10, 1],
      end: [10, 7],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['clojure']), expectedResults)
})

runCase("multi line grids > should locate a left to right word in a different position in a ten line grid", () => {
  const grid = [
    'jefblpepre',
    'camdcimgtc',
    'oivokprjsm',
    'pbwasqroua',
    'rixilelhrs',
    'wolcqlirpc',
    'screeaumgr',
    'alxhpburyi',
    'clojurermt',
    'jalaycalmp',
  ]

  const expectedResults: Matches = {
    clojure: {
      start: [9, 1],
      end: [9, 7],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['clojure']), expectedResults)
})

runCase("multi line grids > should locate a different left to right word in a ten line grid", () => {
  const grid = [
    'jefblpepre',
    'camdcimgtc',
    'oivokprjsm',
    'pbwasqroua',
    'rixilelhrs',
    'wolcqlirpc',
    'screeaumgr',
    'alxhpburyi',
    'clojurermt',
    'jalaycalmp',
  ]
  const expectedResults: Matches = {
    scree: {
      start: [7, 1],
      end: [7, 5],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['scree']), expectedResults)
})

runCase("multiple words > should locate two words written left to right", () => {
  const grid = [
    'aefblpepre',
    'camdcimgtc',
    'oivokprjsm',
    'pbwasqroua',
    'rixilelhrs',
    'wolcqlirpc',
    'screeaumgr',
    'alxhpburyi',
    'jalaycalmp',
    'clojurermt',
    'xjavamtzlp',
  ]
  const expectedResults: Matches = {
    clojure: {
      start: [10, 1],
      end: [10, 7],
    },
    java: {
      start: [11, 2],
      end: [11, 5],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['java', 'clojure']), expectedResults)
})

runCase("different directions > should locate a single word written right to left", () => {
  const grid = ['rixilelhrs']
  const expectedResults: Matches = {
    elixir: {
      start: [1, 6],
      end: [1, 1],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['elixir']), expectedResults)
})

runCase("different directions > should locate multiple words written in different horizontal directions", () => {
  const grid = [
    'jefblpepre',
    'camdcimgtc',
    'oivokprjsm',
    'pbwasqroua',
    'rixilelhrs',
    'wolcqlirpc',
    'screeaumgr',
    'alxhpburyi',
    'jalaycalmp',
    'clojurermt',
  ]
  const expectedResults: Matches = {
    clojure: {
      start: [10, 1],
      end: [10, 7],
    },
    elixir: {
      start: [5, 6],
      end: [5, 1],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['elixir', 'clojure']), expectedResults)
})

runCase("vertical directions > should locate words written top to bottom", () => {
  const grid = [
    'jefblpepre',
    'camdcimgtc',
    'oivokprjsm',
    'pbwasqroua',
    'rixilelhrs',
    'wolcqlirpc',
    'screeaumgr',
    'alxhpburyi',
    'jalaycalmp',
    'clojurermt',
  ]
  const expectedResults: Matches = {
    clojure: {
      start: [10, 1],
      end: [10, 7],
    },
    elixir: {
      start: [5, 6],
      end: [5, 1],
    },
    ecmascript: {
      start: [1, 10],
      end: [10, 10],
    },
  }
  const wordSearch = new WordSearch(grid)
  equalMatches(wordSearch.find(['elixir', 'clojure', 'ecmascript']), expectedResults)
})

runCase("vertical directions > should locate words written bottom to top", () => {
  const grid = [
    'jefblpepre',
    'camdcimgtc',
    'oivokprjsm',
    'pbwasqroua',
    'rixilelhrs',
    'wolcqlirpc',
    'screeaumgr',
    'alxhpburyi',
    'jalaycalmp',
    'clojurermt',
  ]
  const expectedResults: Matches = {
    clojure: {
      start: [10, 1],
      end: [10, 7],
    },
    elixir: {
      start: [5, 6],
      end: [5, 1],
    },
    ecmascript: {
      start: [1, 10],
      end: [10, 10],
    },
    rust: {
      start: [5, 9],
      end: [2, 9],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['elixir', 'clojure', 'ecmascript', 'rust']), expectedResults)
})

runCase("vertical directions > should locate words written top left to bottom right", () => {
  const grid = [
    'jefblpepre',
    'camdcimgtc',
    'oivokprjsm',
    'pbwasqroua',
    'rixilelhrs',
    'wolcqlirpc',
    'screeaumgr',
    'alxhpburyi',
    'jalaycalmp',
    'clojurermt',
  ]
  const expectedResults: Matches = {
    clojure: {
      start: [10, 1],
      end: [10, 7],
    },
    elixir: {
      start: [5, 6],
      end: [5, 1],
    },
    ecmascript: {
      start: [1, 10],
      end: [10, 10],
    },
    rust: {
      start: [5, 9],
      end: [2, 9],
    },
    java: {
      start: [1, 1],
      end: [4, 4],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['clojure', 'elixir', 'ecmascript', 'rust', 'java']), expectedResults)
})

runCase("vertical directions > should locate words written bottom right to top left", () => {
  const grid = [
    'jefblpepre',
    'camdcimgtc',
    'oivokprjsm',
    'pbwasqroua',
    'rixilelhrs',
    'wolcqlirpc',
    'screeaumgr',
    'alxhpburyi',
    'jalaycalmp',
    'clojurermt',
  ]

  const expectedResults: Matches = {
    clojure: {
      start: [10, 1],
      end: [10, 7],
    },
    elixir: {
      start: [5, 6],
      end: [5, 1],
    },
    ecmascript: {
      start: [1, 10],
      end: [10, 10],
    },
    rust: {
      start: [5, 9],
      end: [2, 9],
    },
    java: {
      start: [1, 1],
      end: [4, 4],
    },
    lua: {
      start: [9, 8],
      end: [7, 6],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find([
      'clojure',
      'elixir',
      'ecmascript',
      'rust',
      'java',
      'lua',
    ]), expectedResults)
})

runCase("vertical directions > should locate words written bottom left to top right", () => {
  const grid = [
    'jefblpepre',
    'camdcimgtc',
    'oivokprjsm',
    'pbwasqroua',
    'rixilelhrs',
    'wolcqlirpc',
    'screeaumgr',
    'alxhpburyi',
    'jalaycalmp',
    'clojurermt',
  ]
  const expectedResults: Matches = {
    clojure: {
      start: [10, 1],
      end: [10, 7],
    },
    elixir: {
      start: [5, 6],
      end: [5, 1],
    },
    ecmascript: {
      start: [1, 10],
      end: [10, 10],
    },
    rust: {
      start: [5, 9],
      end: [2, 9],
    },
    java: {
      start: [1, 1],
      end: [4, 4],
    },
    lua: {
      start: [9, 8],
      end: [7, 6],
    },
    lisp: {
      start: [6, 3],
      end: [3, 6],
    },
  }

  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find([
      'clojure',
      'elixir',
      'ecmascript',
      'rust',
      'java',
      'lua',
      'lisp',
    ]), expectedResults)
})

runCase("vertical directions > should locate words written top right to bottom left", () => {
  const grid = [
    'jefblpepre',
    'camdcimgtc',
    'oivokprjsm',
    'pbwasqroua',
    'rixilelhrs',
    'wolcqlirpc',
    'screeaumgr',
    'alxhpburyi',
    'jalaycalmp',
    'clojurermt',
  ]

  const expectedResults: Matches = {
    clojure: {
      start: [10, 1],
      end: [10, 7],
    },
    elixir: {
      start: [5, 6],
      end: [5, 1],
    },
    ecmascript: {
      start: [1, 10],
      end: [10, 10],
    },
    rust: {
      start: [5, 9],
      end: [2, 9],
    },
    java: {
      start: [1, 1],
      end: [4, 4],
    },
    lua: {
      start: [9, 8],
      end: [7, 6],
    },
    lisp: {
      start: [6, 3],
      end: [3, 6],
    },
    ruby: {
      start: [6, 8],
      end: [9, 5],
    },
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find([
      'clojure',
      'elixir',
      'ecmascript',
      'rust',
      'java',
      'lua',
      'lisp',
      'ruby',
    ]), expectedResults)
})

runCase("avoiding false-positives > should fail to locate a word that is not in the puzzle", () => {
  const grid = [
    'jefblpepre',
    'camdcimgtc',
    'oivokprjsm',
    'pbwasqroua',
    'rixilelhrs',
    'wolcqlirpc',
    'screeaumgr',
    'alxhpburyi',
    'jalaycalmp',
    'clojurermt',
  ]

  const expectedResults: Matches = {
    clojure: {
      start: [10, 1],
      end: [10, 7],
    },
    elixir: {
      start: [5, 6],
      end: [5, 1],
    },
    ecmascript: {
      start: [1, 10],
      end: [10, 10],
    },
    rust: {
      start: [5, 9],
      end: [2, 9],
    },
    java: {
      start: [1, 1],
      end: [4, 4],
    },
    lua: {
      start: [9, 8],
      end: [7, 6],
    },
    lisp: {
      start: [6, 3],
      end: [3, 6],
    },
    ruby: {
      start: [6, 8],
      end: [9, 5],
    },
    haskell: undefined,
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find([
      'clojure',
      'elixir',
      'ecmascript',
      'rust',
      'java',
      'lua',
      'lisp',
      'ruby',
      'haskell',
    ]), expectedResults)
})

runCase("avoiding false-positives > should fail to locate words that are not on horizontal, vertical, or diagonal lines", () => {
  const grid = ['abc', 'def']

  const expectedResults: Matches = {
    aef: undefined,
    ced: undefined,
    abf: undefined,
    cbd: undefined,
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['aef', 'ced', 'abf', 'cbd']), expectedResults)
})

runCase("avoiding false-positives > should not concatenate different lines to find a horizontal word", () => {
  const grid = ['abceli', 'xirdfg']

  const expectedResults: Matches = {
    elixir: undefined,
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['elixir']), expectedResults)
})

runCase("avoiding false-positives > should not wrap around horizontally to find a word", () => {
  const grid = ['silabcdefp']

  const expectedResults: Matches = {
    lisp: undefined,
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['lisp']), expectedResults)
})

runCase("avoiding false-positives > should not wrap around vertically to find a word", () => {
  const grid = ['s', 'u', 'r', 'a', 'b', 'c', 't']

  const expectedResults: Matches = {
    rust: undefined,
  }
  const wordSearch = new WordSearch(grid)

  equalMatches(wordSearch.find(['rust']), expectedResults)
})

console.log(`${passed} passed, ${failed} failed`)
