interface Span {
  start: number;
  end: number;
  excess: number;
}

export class Exposure {
  private last: { minute: number; value: number } | undefined;
  private spans: Span[] = [];
  private missing = 0;
  private low: number;
  private high: number;

  constructor(low: number, high: number) {
    this.low = low;
    this.high = high;
  }
  observe(minute: number, value: number): void {
    const last = this.last;
    if (last !== undefined) {
      const duration = minute - last.minute;
      if (duration <= 0) throw new Error("nonmonotonic trace");
      if (duration > 5) this.missing += duration;
      else {
        // The logger holds the previous measurement until the next sample arrives.
        const deviation = Math.max(
          0,
          this.low - last.value,
          last.value - this.high,
        );
        if (deviation > 0)
          this.spans.push({
            start: last.minute,
            end: minute,
            excess: deviation * duration,
          });
      }
    }
    this.last = { minute, value };
  }
  report(id: string): void {
    const excess = this.spans.reduce((n, s) => n + s.excess, 0);
    const duration = this.spans.reduce((n, s) => n + s.end - s.start, 0);
    console.log(
      `${id}: ${duration} minutes outside band, ${excess} tenth-degree minutes, ${this.missing} unobserved minutes`,
    );
    const worst = this.spans
      .slice()
      .sort((a, b) => b.excess - a.excess)
      .at(0);
    if (worst !== undefined)
      console.log(
        `  largest contribution ${worst.excess} at ${worst.start}-${worst.end}`,
      );
  }
}
