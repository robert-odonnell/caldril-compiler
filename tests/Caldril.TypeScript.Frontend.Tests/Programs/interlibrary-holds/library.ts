export interface Catalogued {
  readonly code: string;
  title: string;
}

interface Loan<T extends Catalogued> {
  item: T;
  reader: string;
  due: number;
}

export class Library<T extends Catalogued> {
  private stock = new Map<string, T>();
  private loans = new Map<string, Loan<T>>();

  add(item: T): void {
    if (this.stock.has(item.code))
      throw new Error(`duplicate item ${item.code}`);
    this.stock.set(item.code, item);
  }

  lend(code: string, reader: string, due: number): string {
    const item = this.stock.get(code);
    if (item === undefined) return "unknown item";
    const active = this.loans.get(code);
    if (active !== undefined) return `already with ${active.reader}`;
    this.loans.set(code, { item, reader, due });
    return `due day ${due}`;
  }

  renew(code: string, reader: string, days: number): boolean {
    const loan = this.loans.get(code);
    if (loan === undefined || loan.reader !== reader || days <= 0) return false;
    loan.due += days;
    return true;
  }

  checkIn(code: string): boolean {
    return this.loans.delete(code);
  }

  overdue(day: number): string[] {
    const result: string[] = [];
    for (const { item, reader, due } of this.loans.values()) {
      if (due < day) {
        const late = day - due;
        const unit = late === 1 ? "day" : "days";
        result.push(`${item.code} ${item.title}: ${reader}, ${late} ${unit}`);
      }
    }
    return result;
  }
}
