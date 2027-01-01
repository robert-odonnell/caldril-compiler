import { Bowling } from './bowling.ts'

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

runCase("Bowling > Check game can be scored correctly. > should be able to score a game with all zeros", () => {
  const rolls = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 0)
})

runCase("Bowling > Check game can be scored correctly. > should be able to score a game with no strikes or spares", () => {
  const rolls = [3, 6, 3, 6, 3, 6, 3, 6, 3, 6, 3, 6, 3, 6, 3, 6, 3, 6, 3, 6]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 90)
})

runCase("Bowling > Check game can be scored correctly. > a spare followed by zeros is worth ten points", () => {
  const rolls = [6, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 10)
})

runCase("Bowling > Check game can be scored correctly. > points scored in the roll after a spare are counted twice", () => {
  const rolls = [6, 4, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 16)
})

runCase("Bowling > Check game can be scored correctly. > consecutive spares each get a one roll bonus", () => {
  const rolls = [5, 5, 3, 7, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 31)
})

runCase("Bowling > Check game can be scored correctly. > a spare in the last frame gets a one roll bonus that is counted once", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7, 3, 7,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 17)
})

runCase("Bowling > Check game can be scored correctly. > a strike earns ten points in a frame with a single roll", () => {
  const rolls = [10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 10)
})

runCase("Bowling > Check game can be scored correctly. > points scored in the two rolls after a strike are counted twice as a bonus", () => {
  const rolls = [10, 5, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 26)
})

runCase("Bowling > Check game can be scored correctly. > consecutive strikes each get the two roll bonus", () => {
  const rolls = [10, 10, 10, 5, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 81)
})

runCase("Bowling > Check game can be scored correctly. > a strike in the last frame gets a two roll bonues that is counted once", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10, 7, 1,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 18)
})

runCase("Bowling > Check game can be scored correctly. > rolling a spare with the two roll bonus does not get a bonus roll", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10, 7, 3,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 20)
})

runCase("Bowling > Check game can be scored correctly. > strikes with the two roll bonus do not get bonus rolls", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10, 10, 10,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 30)
})

runCase("Bowling > Check game can be scored correctly. > last two strikes followed by only last bonus with non strike points", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10, 10, 0, 1,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 31)
})

runCase("Bowling > Check game can be scored correctly. > a strike with the one roll bonus after a spare in the last frame does not get a bonus", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7, 3, 10,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 20)
})

runCase("Bowling > Check game can be scored correctly. > all strikes is a perfect game", () => {
  const rolls = [10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 300)
})

runCase("Bowling > Check game rules. > rolls cannot score negative points", () => {
  const bowling = new Bowling()
  throwsMessage(() => {
    bowling.roll(-1)
  }, 'Negative roll is invalid', true)
})

runCase("Bowling > Check game rules. > a roll cannot score more than 10 points", () => {
  const bowling = new Bowling()
  throwsMessage(() => {
    bowling.roll(11)
  }, 'Pin count exceeds pins on the lane', true)
})

runCase("Bowling > Check game rules. > two rolls in a frame cannot score more than 10 points", () => {
  const bowling = new Bowling()
  bowling.roll(5)
  throwsMessage(() => {
    bowling.roll(6)
  }, 'Pin count exceeds pins on the lane', true)
})

runCase("Bowling > Check game rules. > bonus roll after a strike in the last frame cannot score more than 10 points", () => {
  const rolls = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  throwsMessage(() => {
    bowling.roll(11)
  }, 'Pin count exceeds pins on the lane', true)
})

runCase("Bowling > Check game rules. > two bonus rolls after a strike in the last frame cannot score more than 10 points", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10, 5,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  throwsMessage(() => {
    bowling.roll(6)
  }, 'Pin count exceeds pins on the lane', true)
})

runCase("Bowling > Check game rules. > two bonus rolls after a strike in the last frame can score more than 10 points if one is a strike", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10, 10, 6,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  equalNumber(bowling.score(), 26)
})

runCase("Bowling > Check game rules. > the second bonus rolls after a strike in the last frame cannot be a strike if the first one is not a strike", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10, 6,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  throwsMessage(() => {
    bowling.roll(10)
  }, 'Pin count exceeds pins on the lane', true)
})

runCase("Bowling > Check game rules. > second bonus roll after a strike in the last frame cannot score more than 10 points", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10, 10,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  throwsMessage(() => {
    bowling.roll(11)
  }, 'Pin count exceeds pins on the lane', true)
})

runCase("Bowling > Check game rules. > an unstarted game cannot be scored", () => {
  const bowling = new Bowling()
  throwsMessage(() => {
    bowling.score()
  }, 'Score cannot be taken until the end of the game', true)
})

runCase("Bowling > Check game rules. > an incomplete game cannot be scored", () => {
  const rolls = [0, 0]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  throwsMessage(() => {
    bowling.score()
  }, 'Score cannot be taken until the end of the game', true)
})

runCase("Bowling > Check game rules. > cannot roll if game already has ten frames", () => {
  const rolls = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  throwsMessage(() => {
    bowling.roll(0)
  }, 'Cannot roll after game is over', true)
})

runCase("Bowling > Check game rules. > bonus rolls for a strike in the last frame must be rolled before score can be calculated", () => {
  const rolls = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  throwsMessage(() => {
    bowling.score()
  }, 'Score cannot be taken until the end of the game', true)
})

runCase("Bowling > Check game rules. > both bonus rolls for a strike in the last frame must be rolled before score can be calculated", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10, 10,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  throwsMessage(() => {
    bowling.score()
  }, 'Score cannot be taken until the end of the game', true)
})

runCase("Bowling > Check game rules. > bonus roll for a spare in the last frame must be rolled before score can be calculated", () => {
  const rolls = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7, 3]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  throwsMessage(() => {
    bowling.score()
  }, 'Score cannot be taken until the end of the game', true)
})

runCase("Bowling > Check game rules. > cannot roll after bonus roll for spare", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7, 3, 2,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  throwsMessage(() => {
    bowling.roll(2)
  }, 'Cannot roll after game is over', true)
})

runCase("Bowling > Check game rules. > cannot roll after bonus rolls for strike", () => {
  const rolls = [
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10, 3, 2,
  ]
  const bowling = new Bowling()
  rolls.forEach((roll) => {
    bowling.roll(roll)
  })
  throwsMessage(() => {
    bowling.roll(2)
  }, 'Cannot roll after game is over', true)
})

console.log(`${passed} passed, ${failed} failed`)
