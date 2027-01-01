import { Journeys } from "./journeys.ts";
import { Lift, type Ride } from "./lift.ts";
import { Heap } from "./heap.ts";

type Call = { tick: number; priority: number; ride: Ride };
type Car = { id: string; lift: Lift; distance: number; served: number };
type Score = (car: Car, ride: Ride) => number;

const nearest: Score = (car, ride) =>
  Math.abs(car.lift.floor - ride.from) + 2 * car.lift.workload;
const sweeping: Score = (car, ride) => {
  const distance = Math.abs(car.lift.floor - ride.from);
  const direction = ride.to > ride.from ? 1 : -1;
  const onWay =
    car.lift.heading === direction &&
    (ride.from - car.lift.floor) * direction >= 0;
  return distance + car.lift.workload + (car.lift.busy && !onWay ? 6 : 0);
};

function simulate(name: string, calls: Call[], score: Score): void {
  const cars: Car[] = [
    { id: "A", lift: new Lift(0), distance: 0, served: 0 },
    { id: "B", lift: new Lift(6), distance: 0, served: 0 },
  ];
  const journeys = new Journeys();
  const queue = new Heap<Call>((a, b) =>
    a.tick !== b.tick ? a.tick < b.tick : a.priority > b.priority,
  );
  for (const call of calls) queue.put(call);
  const scheduled: Call[] = [];
  while (queue.size > 0) scheduled.push(queue.take()!);
  let index = 0;
  console.log(name);
  for (
    let tick = 0;
    index < scheduled.length || cars.some((c) => c.lift.busy);
    tick++
  ) {
    while (index < scheduled.length && scheduled[index].tick === tick) {
      const call = scheduled[index++];
      const ranked = cars
        .slice()
        .sort((a, b) => score(a, call.ride) - score(b, call.ride));
      const car = ranked[0];
      car.lift.request(call.ride);
      car.served++;
      journeys.call(call.ride.name, tick, car.id);
      console.log(
        `${tick} call ${call.ride.name} ${call.ride.from}->${call.ride.to} by ${car.id}`,
      );
    }
    const moves: string[] = [];
    for (const car of cars) {
      if (!car.lift.busy) continue;
      const from = car.lift.floor;
      const stop = car.lift.step();
      car.distance += Math.abs(car.lift.floor - from);
      journeys.stop(car.id, tick, stop);
      moves.push(
        `${car.id} ${stop.floor}: off [${stop.off.join(",")}] on [${stop.on.join(",")}] next ${stop.next}`,
      );
    }
    console.log(`${tick} ${moves.join(" | ")}`);
  }
  journeys.report();
  for (const c of cars)
    console.log(`${c.id}: ${c.distance} floors, ${c.served} calls`);
}

const calls: Call[] = [
  { tick: 0, priority: 2, ride: { name: "Léa", from: 0, to: 4 } },
  { tick: 0, priority: 1, ride: { name: "Bo", from: 5, to: 2 } },
  { tick: 1, priority: 1, ride: { name: "Ivo", from: 2, to: 6 } },
  { tick: 2, priority: 2, ride: { name: "Mio", from: 4, to: 0 } },
  { tick: 3, priority: 1, ride: { name: "Ada", from: 2, to: 0 } },
  { tick: 5, priority: 1, ride: { name: "Paz", from: 3, to: 5 } },
];

simulate("nearest", calls, nearest);
simulate("directional", calls, sweeping);
