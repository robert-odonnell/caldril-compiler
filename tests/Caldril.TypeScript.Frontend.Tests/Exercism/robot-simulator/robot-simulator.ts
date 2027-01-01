export class InvalidInputError extends Error {
  constructor(message: string) {
    super()
    this.message = message === '' ? 'Invalid Input' : message
  }
}

type Bearing = 'north' | 'south' | 'east' | 'west'
type Instruction = 'turnLeft' | 'turnRight' | 'advance'

export class Robot {
  public coordinates: [number, number]
  public bearing: Bearing

  private static instructions(s: string): Instruction[] {
    return [...s].map((character) => {
      switch (character) {
        case 'L':
          return 'turnLeft'
        case 'R':
          return 'turnRight'
        case 'A':
          return 'advance'
        default:
          throw new InvalidInputError(
            `${character} is not a valid instruction character.`
          )
      }
    })
  }

  constructor() {
    this.coordinates = [0, 0]
    this.bearing = 'north'
  }

  private setDirection(next: string) {
    if (next !== 'north' && next !== 'south' && next !== 'east' && next !== 'west') {
      throw new InvalidInputError('Invalid Robot Bearing')
    }

    this.bearing = next
  }

  private advance(): void {
    if (this.bearing === 'north') {
      this.coordinates[1] += 1
    } else if (this.bearing === 'south') {
      this.coordinates[1] -= 1
    } else if (this.bearing === 'east') {
      this.coordinates[0] += 1
    } else if (this.bearing === 'west') {
      this.coordinates[0] -= 1
    }
  }

  private turnLeft(): void {
    if (this.bearing === 'north') {
      this.setDirection('west')
    } else if (this.bearing === 'south') {
      this.setDirection('east')
    } else if (this.bearing === 'east') {
      this.setDirection('north')
    } else if (this.bearing === 'west') {
      this.setDirection('south')
    }
  }

  private turnRight(): void {
    if (this.bearing === 'north') {
      this.setDirection('east')
    } else if (this.bearing === 'south') {
      this.setDirection('west')
    } else if (this.bearing === 'east') {
      this.setDirection('south')
    } else if (this.bearing === 'west') {
      this.setDirection('north')
    }
  }

  public place(args: { x: number; y: number; direction: string }): void {
    this.coordinates = [args.x, args.y]
    this.setDirection(args.direction)
  }

  public evaluate(s: string): void {
    Robot.instructions(s).forEach((instruction) => {
      if (instruction === 'turnLeft') this.turnLeft()
      else if (instruction === 'turnRight') this.turnRight()
      else this.advance()
    })
  }
}
