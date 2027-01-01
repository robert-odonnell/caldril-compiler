import { convergence, energyDrift, measuredPeriod, separation } from "./analysis.ts";
import { ExplicitEuler, Leapfrog, RungeKutta4 } from "./integrators.ts";
import type { Integrator } from "./integrators.ts";
import { agm, DampedOscillator, LabError, Pendulum, TwoBody } from "./systems.ts";

const euler = new ExplicitEuler();
const leapfrog = new Leapfrog();
const rk4 = new RungeKutta4();
const methods: Integrator[] = [euler, leapfrog, rk4];

const sci = (value: number): string => value.toExponential(2);
// A magnitude that may be nothing but rounding noise is not printed digit by digit.
const magnitude = (value: number): string => (Math.abs(value) < 1e-9 ? "< 1e-9" : sci(Math.abs(value)));
const radians = (degrees: number): number => (degrees * Math.PI) / 180;

function row(cells: readonly string[], widths: readonly number[]): string {
  return cells.map((cell, i) => (i === 0 ? cell.padEnd(widths[i]) : cell.padStart(widths[i]))).join("");
}

// Prints what the action gives, or the lab's error that stopped it.
function attempt(label: string, action: () => string): void {
  try {
    console.log(`${label}: ${action()}`);
  } catch (error) {
    if (!(error instanceof LabError)) {
      throw error;
    }
    console.log(`${label}: ${error.name}: ${error.message}`);
  }
}

// A seconds pendulum: its small swings take 2 s, so its length is g / pi^2.
const gravity = 9.80665;
const pendulum = new Pendulum(gravity, gravity / (Math.PI * Math.PI));

console.log("-- a seconds pendulum released at 2.5 rad: energy drift over 10 s at a step of 0.01 s");
const driftWidths = [10, 7, 13, 18, 15, 18];
console.log(row(["method", "order", "force calls", "drift at the end", "largest drift", "at half the step"], driftWidths));
for (const method of methods) {
  const whole = method.run(pendulum, pendulum.release(2.5), 0.01, 1000);
  const halved = method.run(pendulum, pendulum.release(2.5), 0.005, 2000);
  const [final, largest] = energyDrift(whole);
  const calls = String((whole.samples - 1) * method.evaluations);
  const cells = [method.name, String(method.order), calls, sci(final), sci(largest), sci(energyDrift(halved)[1])];
  console.log(row(cells, driftWidths));
}

console.log("-- periods in seconds: the small-angle formula gives 2.000000 at every amplitude");
const periodWidths = [10, 13, 14, 23, 21];
console.log(row(["amplitude", "exact (AGM)", "rk4 measured", "leapfrog - exact (us)", "exact / small-angle"], periodWidths));
let worstRk4 = 0;
for (const degrees of [5, 30, 90, 150, 175]) {
  const amplitude = radians(degrees);
  const exact = pendulum.exactPeriod(amplitude);
  const steps = Math.ceil((1.5 * exact) / 0.005);
  const byRk4 = measuredPeriod(rk4.run(pendulum, pendulum.release(amplitude), 0.005, steps), 0);
  const byLeapfrog = measuredPeriod(leapfrog.run(pendulum, pendulum.release(amplitude), 0.005, steps), 0);
  worstRk4 = Math.max(worstRk4, Math.abs(byRk4 - exact));
  const ratio = (exact / pendulum.smallAnglePeriod).toFixed(6);
  const late = ((byLeapfrog - exact) * 1e6).toFixed(1);
  console.log(row([`${degrees} deg`, exact.toFixed(6), byRk4.toFixed(6), late, ratio], periodWidths));
}
console.log(`rk4 agrees with the exact period within 1e-7 s at every amplitude: ${worstRk4 < 1e-7}`);
console.log(`agm(1, sqrt 2) = ${agm(1, Math.sqrt(2)).toFixed(12)}; small-angle period ${pendulum.smallAnglePeriod.toFixed(6)} s`);

console.log("-- a damped spring x'' = -4 x - 0.4 x', released at x = 1: the state at t = 5 against the closed form");
const spring = new DampedOscillator(4, 0.4);
const rest = spring.exact(0);
const target = spring.exact(5);
const energyLeft = spring.energy(target) / spring.energy(rest);
console.log(`closed form: x(5) = ${target.position[0].toFixed(6)}, v(5) = ${target.velocity[0].toFixed(6)}, energy left ${energyLeft.toFixed(6)}`);
const orderWidths = [10, 17, 13, 16, 13];
console.log(row(["method", "error, h = 0.05", "error, h/2", "observed order", "energy left"], orderWidths));
for (const method of methods) {
  const study = convergence(method, spring, rest, 5, 100, (end) => Math.abs(end.position[0] - target.position[0]));
  const left = (spring.energy(study.fineRun.last) / spring.energy(rest)).toFixed(6);
  console.log(row([method.name, sci(study.coarse), sci(study.fine), study.observedOrder.toFixed(2), left], orderWidths));
}

console.log("-- a two-body orbit of eccentricity 0.6: one period in 1000 steps, back to the start");
const sun = new TwoBody(1);
const start = sun.periapsis(1, 0.6);
const year = sun.period(1);
const orbitWidths = [10, 15, 16, 14, 22];
console.log(row(["method", "closure error", "observed order", "energy drift", "angular momentum off"], orbitWidths));
for (const method of methods) {
  const study = convergence(method, sun, start, year, 1000, (end) => separation(end, start));
  const orbit = study.coarseRun;
  const turned = sun.angularMomentum(orbit.last) - sun.angularMomentum(start);
  const cells = [method.name, sci(study.coarse), study.observedOrder.toFixed(2), sci(energyDrift(orbit)[0]), magnitude(turned)];
  console.log(row(cells, orbitWidths));
}
const apoapsis = leapfrog.run(sun, start, year / 1000, 500).last;
console.log(`after half a period the leapfrog orbit is at x = ${apoapsis.position[0].toFixed(5)} (apoapsis is -1.6)`);

console.log("-- what the lab refuses");
attempt("a step of zero", () => String(rk4.run(pendulum, pendulum.release(1), 0, 10).samples));
attempt("half a step count", () => String(rk4.run(pendulum, pendulum.release(1), 0.01, 2.5).samples));
attempt("a pendulum released upright", () => pendulum.exactPeriod(Math.PI).toFixed(6));
attempt("a period from half a swing", () => measuredPeriod(rk4.run(pendulum, pendulum.release(0.5), 0.01, 120), 0).toFixed(6));
attempt("an overdamped spring in closed form", () => new DampedOscillator(4, 5).exact(1).position[0].toFixed(6));
attempt("an orbit that never closes", () => sun.periapsis(1, 1.2).position[0].toFixed(6));
