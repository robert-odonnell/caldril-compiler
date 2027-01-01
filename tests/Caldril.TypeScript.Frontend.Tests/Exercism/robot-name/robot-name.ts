/**
 * generates a random number from 0 to maximum-1
 *
 * random(5) => generates an integer 0 - 4
 *
 * @param maximum - max limit of generated number
 */
let seed = 901
const rand = (maximum: number): number => {
  seed = (seed * 48271) % 2147483647
  return seed % maximum
}

class NameDatabase {
  private static ALPHABET = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ'
  private readonly capacity = NameDatabase.ALPHABET.length ** 2 * 1000
  private remaining = this.capacity
  private next = rand(this.capacity)

  public releaseNames(): void {
    this.remaining = this.capacity
    this.next = rand(this.capacity)
  }

  public fetchNewName(): string {
    if (this.remaining === 0) throw new Error('no more names')
    // A full-period permutation of the ordinals. The increment is coprime
    // to 676000 and the multiplier minus one is divisible by 4, 5 and 13.
    const name = this.next
    this.next = (261 * name + 48271) % this.capacity
    this.remaining--

    const alphabet = NameDatabase.ALPHABET
    const pair = Math.floor(name / 1000)
    const a = alphabet.charAt(Math.floor(pair / alphabet.length))
    const b = alphabet.charAt(pair % alphabet.length)
    return `${a}${b}${(name % 1000).toString().padStart(3, '0')}`
  }
}

const RobotsDB = new NameDatabase()

export class Robot {
  private _name = ''

  public get name(): string {
    return this._name
  }

  constructor() {
    this.resetName()
  }

  public resetName(): void {
    this._name = RobotsDB.fetchNewName()
  }

  public static releaseNames(): void {
    RobotsDB.releaseNames()
  }
}
