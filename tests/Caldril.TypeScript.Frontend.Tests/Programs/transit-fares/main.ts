import { Network } from "./network.ts";

const transit = new Network();
transit.add("port", "market", 7);
transit.add("port", "mill", 2);
transit.add("mill", "market", 1);
transit.add("market", "park", 3);
transit.add("mill", "park", 9);
transit.add("park", "port", 2);
transit.add("market", "museum", 0);
transit.add("island", "pier", 1);

for (const from of ["port", "park", "museum", "island"]) {
  console.log(`departing ${from}`);
  for (const to of ["port", "market", "museum", "pier"]) {
    const trip = transit.cheapest(from, to);
    if (trip === undefined) {
      console.log(`  ${to}: no service`);
    } else {
      console.log(`  ${to}: ${trip.fare} via ${trip.via.join(" > ")}`);
    }
  }
}
