// The calibration curve gives flow at a motor speed, measured above idle.
// Recover the speed for a requested flow using a bracketed Newton iteration.
interface Curve {
  linear: number;
  cubic: number;
  limit: number;
}

interface Setting {
  speed: number;
  steps: number;
}

function flow(curve: Curve, speed: number): number {
  return speed * (curve.linear + curve.cubic * speed * speed);
}

function setting(curve: Curve, target: number): Setting {
  if (curve.linear < 0 || curve.cubic < 0 || curve.limit <= 0) {
    throw new Error("invalid calibration");
  }
  const maximum = flow(curve, curve.limit);
  if (target < 0 || target > maximum) {
    throw new Error("outside pump range");
  }
  if (target === 0) return { speed: 0, steps: 0 };
  if (target === maximum) return { speed: curve.limit, steps: 0 };

  let low = 0;
  let high = curve.limit;
  let speed = low;
  for (let steps = 1; steps <= 50; steps++) {
    const error = flow(curve, speed) - target;
    if (Math.abs(error) < 0.0000001) {
      return { speed, steps };
    }
    if (error > 0) {
      high = speed;
    } else {
      low = speed;
    }
    const slope = curve.linear + 3 * curve.cubic * speed * speed;
    if (slope > 0) {
      const guess = speed - error / slope;
      if (guess > low && guess < high) {
        speed = guess;
        continue;
      }
    }
    speed = (low + high) / 2;
  }
  throw new Error("calibration did not converge");
}

function chart(name: string, curve: Curve, targets: number[]): void {
  console.log(name);
  for (const target of targets) {
    try {
      const { speed, steps } = setting(curve, target);
      const actual = flow(curve, speed);
      console.log(
        `  demand ${target}: speed ${speed.toFixed(3)}, flow ${actual.toFixed(3)}, steps ${steps}`,
      );
    } catch (error) {
      if (!(error instanceof Error)) throw error;
      console.log(`  demand ${target}: ${error.message}`);
    }
  }
}

chart("transfer pump", {
  linear: 2,
  cubic: 0.25,
  limit: 8,
}, [0, 2, 6, 38, 140, 144, 150]);

chart("circulator", {
  linear: 0,
  cubic: 1,
  limit: 5,
}, [-1, 1, 8, 27, 64, 125]);
