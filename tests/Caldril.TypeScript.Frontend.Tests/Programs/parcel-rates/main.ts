interface Parcel {
  grams: number;
  zone: number;
  insured: boolean;
}

abstract class Tariff {
  static quotesIssued = 0;
  readonly name: string;
  private surcharge = 0;

  constructor(name: string) {
    this.name = name;
  }

  get fuelPercent(): number {
    return this.surcharge;
  }

  set fuelPercent(percent: number) {
    if (!Number.isInteger(percent) || percent < 0 || percent > 100) {
      throw new Error("fuel percent must be from 0 to 100");
    }
    this.surcharge = percent;
  }

  abstract baseCents(parcel: Parcel): number;

  insurance(parcel: Parcel): number {
    return parcel.insured ? 150 : 0;
  }

  quote(parcel: Parcel): number {
    const base = this.baseCents(parcel);
    const fuel = Math.ceil(base * this.fuelPercent / 100);
    Tariff.quotesIssued++;
    return base + fuel + this.insurance(parcel);
  }
}

class Ground extends Tariff {
  baseCents(parcel: Parcel): number {
    return 160 + 45 * Math.ceil(parcel.grams / 500) + 30 * parcel.zone;
  }
}

class Express extends Tariff {
  baseCents(parcel: Parcel): number {
    return 350 + 60 * Math.ceil(parcel.grams / 250) + 55 * parcel.zone;
  }

  override insurance(parcel: Parcel): number {
    // Express already covers light parcels.
    return parcel.grams <= 500 ? 0 : super.insurance(parcel);
  }
}

const ground = new Ground("ground");
const express = new Express("express");
const services: Tariff[] = [ground, express];
const shipments: Parcel[] = [
  { grams: 250, zone: 0, insured: false },
  { grams: 500, zone: 1, insured: true },
  { grams: 501, zone: 2, insured: true },
];

for (const percent of [0, 8]) {
  for (const service of services) {
    service.fuelPercent = percent;
    console.log(`${service.name} with ${service.fuelPercent}% fuel`);
    for (const parcel of shipments) {
      const price = service.quote(parcel);
      console.log(`  ${parcel.grams}g zone ${parcel.zone}: ${price} cents`);
    }
  }
}

try {
  ground.fuelPercent = -5;
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(`rejected: ${error.message}, still ${ground.fuelPercent}%`);
}
console.log(`quotes issued: ${Tariff.quotesIssued}`);
