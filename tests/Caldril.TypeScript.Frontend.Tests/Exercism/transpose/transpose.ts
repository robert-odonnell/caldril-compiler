const fillColumn: (t: string[], l: string, r: number) => void = (
  transposed,
  fromSource,
  toColumn
) => {
  for (let row = 0; row < fromSource.length; row++) {
    const current = transposed.at(row) ?? ''
    const next = current.padEnd(toColumn) + fromSource.charAt(row)
    if (row === transposed.length) transposed.push(next)
    else transposed.splice(row, 1, next)
  }
}

export function transpose(lines: string[]): string[] {
  const transposed: string[] = []
  for (let toColumn = 0; toColumn < lines.length; toColumn++)
    fillColumn(transposed, lines[toColumn], toColumn)

  return transposed
}
