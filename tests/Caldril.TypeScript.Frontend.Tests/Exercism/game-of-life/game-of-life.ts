export class GameOfLife {
  constructor(private matrix: number[][]) {}

  public tick(): void {
    if (this.matrix.length === 0) {
      return
    }
    const rows = this.matrix.length
    const cols = this.matrix[0].length

    const newMatrix: number[][] = []

    for (let row = 0; row < rows; row++) {
      const next: number[] = []
      for (let col = 0; col < cols; col++) {
        let liveNeighbors = 0
        for (let newRow = row - 1; newRow <= row + 1; newRow++) {
          for (let newCol = col - 1; newCol <= col + 1; newCol++) {
            if (newRow === row && newCol === col) {
              continue
            }
            if (newRow >= 0 && newRow < rows && newCol >= 0 && newCol < cols) {
              liveNeighbors += this.matrix.at(newRow)?.at(newCol) ?? 0
            }
          }
        }

        let cell = this.matrix.at(row)?.at(col) ?? 0
        if (cell === 1) {
          if (liveNeighbors < 2 || liveNeighbors > 3) {
            cell = 0
          }
        } else {
          if (liveNeighbors === 3) {
            cell = 1
          }
        }

        next.push(cell)
      }
      newMatrix.push(next)
    }

    this.matrix = newMatrix
  }

  public state(): number[][] {
    return this.matrix
  }
}
