export class Matrix {
  private description: string
  public rows: number[][] = new Array<number[]>()
  public columns: number[][] = new Array<number[]>()

  constructor(description: string) {
    this.description = description
    this.parseMatrix()
  }

  private parseMatrix(): void {
    this.parseRows()
    this.parseColumns()
  }

  private parseRows(): void {
    this.rows = this.description.split('\n').map((row) => {
      return row.split(' ').map((char) => {
        return parseInt(char, 10)
      })
    })
  }

  private parseColumns(): void {
    const columnsLength = this.rows.at(0)?.length ?? 0
    for (let i = 0; i < columnsLength; i++) {
      const column: number[] = []
      for (const row of this.rows) {
        const value = row.at(i)
        if (value === undefined) throw new Error('Missing cell')
        column.push(value)
      }
      this.columns.push(column)
    }
  }
}
