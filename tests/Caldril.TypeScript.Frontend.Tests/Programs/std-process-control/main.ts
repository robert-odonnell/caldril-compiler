import { Sample, correlation } from "./stats.ts";

interface Batch {
  lot: string;
  line: string;
  grams: number[];
}

interface Limits {
  centre: number;
  sigma: number;
}

class ControlChart {
  private previous: number[] = [];
  private limits: Limits;

  constructor(limits: Limits) {
    this.limits = limits;
  }
  classify(mean: number): string[] {
    const z = (mean - this.limits.centre) / this.limits.sigma;
    this.previous.push(z);
    if (this.previous.length > 5) this.previous.shift();
    const findings: string[] = [];
    if (Math.abs(z) > 3) findings.push("beyond control limit");
    const recent = this.previous.slice(-3);
    if (
      recent.filter((x) => x > 2).length >= 2 ||
      recent.filter((x) => x < -2).length >= 2
    )
      findings.push("two beyond warning");
    if (
      this.previous.length === 5 &&
      (this.previous.every((x) => x > 0) || this.previous.every((x) => x < 0))
    )
      findings.push("one-sided run");
    return findings;
  }
}

function limits(batches: Batch[]): Limits {
  const means = new Sample();
  for (const batch of batches)
    means.add(new Sample().add(...batch.grams).mean());
  return { centre: means.mean(), sigma: means.standardDeviation() };
}

function analyse(reference: Batch[], production: Batch[]): void {
  const charts = new Map<string, ControlChart>();
  const history = new Map<string, number[]>();
  for (const line of new Set(reference.map((b) => b.line))) {
    const band = limits(reference.filter((b) => b.line === line));
    if (band.sigma <= 0) throw new Error("no baseline variation on " + line);
    charts.set(line, new ControlChart(band));
    console.log(
      `${line} reference mean ${band.centre.toFixed(2)}, sd ${band.sigma.toFixed(2)}`,
    );
  }
  for (const batch of production) {
    const chart = charts.get(batch.line);
    if (chart === undefined) throw new Error("uncalibrated line");
    const sample = new Sample().add(...batch.grams);
    const mean = sample.mean();
    const warnings = chart.classify(mean);
    const track = history.get(batch.line) ?? [];
    track.push(mean);
    history.set(batch.line, track);
    console.log(
      `${batch.line}/${batch.lot} median ${sample.median()}, mean ${mean.toFixed(2)} [${warnings.join(", ")}]`,
    );
  }
  for (const [line, means] of history) {
    const ranks = means.map((_, i) => i + 1);
    const sample = new Sample().add(...means);
    console.log(
      `${line}: trend ${correlation(ranks, means).toFixed(3)}, P90 ${sample.percentile(90).toFixed(2)}`,
    );
    for (const b of sample.histogram(3))
      console.log(`  ${b.from.toFixed(1)}..${b.to.toFixed(1)}: ${b.count}`);
  }
}

function batch(line: string, lot: string, grams: number[]): Batch {
  return { line, lot, grams };
}

const baseline = [
  batch("east", "E1", [98, 100, 99]),
  batch("east", "E2", [101, 99, 100]),
  batch("east", "E3", [102, 101, 100]),
  batch("west", "W1", [46, 50, 48]),
  batch("west", "W2", [49, 50, 51]),
  batch("west", "W3", [52, 53, 51]),
];
const production = [
  batch("east", "E4", [102, 103, 103]),
  batch("west", "W4", [49, 48, 50]),
  batch("east", "E5", [102, 104, 103]),
  batch("west", "W5", [47, 48, 46]),
  batch("east", "E6", [103, 103, 104]),
  batch("west", "W6", [49, 47, 46]),
  batch("east", "E7", [101, 101, 102]),
  batch("west", "W7", [46, 44, 45]),
  batch("east", "E8", [104, 103, 102]),
  batch("west", "W8", [45, 43, 44]),
  batch("east", "E9", [100, 101, 99]),
];

analyse(baseline, production);

interface Incident {
  line: string;
  first: string;
  last: string;
  batches: number;
  reasons: Set<string>;
}

function incidentReport(reference: Batch[], production: Batch[]): void {
  const charts = new Map<string, ControlChart>();
  const open = new Map<string, Incident>();
  const completed: Incident[] = [];
  for (const b of production) {
    let chart = charts.get(b.line);
    if (chart === undefined) {
      chart = new ControlChart(
        limits(reference.filter((r) => r.line === b.line)),
      );
      charts.set(b.line, chart);
    }
    const warnings = chart.classify(new Sample().add(...b.grams).mean());
    const current = open.get(b.line);
    if (warnings.length === 0) {
      if (current !== undefined) {
        completed.push(current);
        open.delete(b.line);
      }
      continue;
    }
    const incident = current ?? {
      line: b.line,
      first: b.lot,
      last: b.lot,
      batches: 0,
      reasons: new Set<string>(),
    };
    incident.last = b.lot;
    incident.batches++;
    for (const reason of warnings) incident.reasons.add(reason);
    open.set(b.line, incident);
  }
  for (const i of [...completed, ...open.values()]) {
    console.log(
      `review ${i.line} ${i.first}-${i.last}: ${i.batches} lots; ${[...i.reasons].join(", ")}`,
    );
  }
}

incidentReport(baseline, production);
