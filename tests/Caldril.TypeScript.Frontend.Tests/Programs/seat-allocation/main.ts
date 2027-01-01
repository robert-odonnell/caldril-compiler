interface District {
  name: string;
  residents: number;
}

interface Share {
  district: District;
  seats: number;
  remainder: number;
}

// Hamilton apportionment. Rank the integer remainders directly so rounding
// a printed quota can never change which district gets the last seat.
function allocate(districts: District[], seats: number): Share[] {
  if (!Number.isSafeInteger(seats) || seats < 0) {
    throw new Error("invalid seat count");
  }
  let total = 0;
  for (const { residents } of districts) {
    if (!Number.isSafeInteger(residents) || residents < 0) {
      throw new Error("invalid population");
    }
    total += residents;
  }
  // Every district product is bounded by the combined population times seats.
  if (total === 0 || !Number.isSafeInteger(total * Math.max(seats, 1))) {
    throw new Error("population outside allocation range");
  }

  const shares: Share[] = [];
  let left = seats;
  for (const district of districts) {
    const numerator = district.residents * seats;
    const whole = Math.floor(numerator / total);
    shares.push({ district, seats: whole, remainder: numerator % total });
    left -= whole;
  }
  // Break ties by district name. Keep the report in its original order.
  const ranking = [...shares].sort((a, b) => {
    if (a.remainder !== b.remainder) return b.remainder - a.remainder;
    if (a.district.name < b.district.name) return -1;
    if (a.district.name > b.district.name) return 1;
    return 0;
  });
  for (let i = 0; i < left; i++) {
    const share = ranking.at(i);
    if (share === undefined) throw new Error("Missing district");
    share.seats++;
  }
  return shares;
}

function report(districts: District[], seats: number): void {
  console.log(`council of ${seats}`);
  const shares = allocate(districts, seats);
  let assigned = 0;
  for (const { district, seats, remainder } of shares) {
    console.log(`  ${district.name}: ${seats}, remainder ${remainder}`);
    assigned += seats;
  }
  if (assigned !== seats) throw new Error("unallocated seat");
  console.log(`  assigned ${assigned}`);
}

const wards: District[] = [
  { name: "Port", residents: 975 },
  { name: "Meadow", residents: 600 },
  { name: "Market", residents: 600 },
  { name: "Hill", residents: 225 },
  { name: "Annex", residents: 0 },
];

for (const size of [0, 3, 4, 16]) {
  report(wards, size);
}

try {
  report([{ name: "Annex", residents: 0 }], 2);
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(error.message);
}
