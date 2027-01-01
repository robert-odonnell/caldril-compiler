import { Angle, clamp } from "./angle.ts";

// The sun's height above the horizon. The hour angle is zero at local noon and grows 15 degrees an hour.
export function elevation(latitude: Angle, declination: Angle, hourAngle: Angle): Angle {
  const sine = latitude.sin() * declination.sin() + latitude.cos() * declination.cos() * hourAngle.cos();
  return Angle.ofRadians(Math.asin(clamp(sine)));
}

// The sun's direction along the horizon, clockwise from north.
export function azimuth(latitude: Angle, declination: Angle, hourAngle: Angle): Angle {
  const y = -hourAngle.sin() * declination.cos();
  const x = declination.sin() * latitude.cos() - declination.cos() * latitude.sin() * hourAngle.cos();
  return Angle.ofRadians(Math.atan2(y, x)).asBearing();
}

// At noon the sun stands 90 degrees less the gap between latitude and declination.
export function noonElevation(latitude: Angle, declination: Angle): Angle {
  const gap = latitude.minus(declination).degrees;
  return Angle.ofDegrees(90 - (gap < 0 ? -gap : gap));
}

export type Daylight =
  | { readonly kind: "day"; readonly hours: number; readonly sunriseAzimuth: Angle }
  | { readonly kind: "midnight sun" }
  | { readonly kind: "polar night" };

// The time the centre of the sun spends above a level horizon, without refraction.
export function daylight(latitude: Angle, declination: Angle): Daylight {
  const cosine = -(latitude.sin() * declination.sin()) / (latitude.cos() * declination.cos());
  if (cosine <= -1) {
    return { kind: "midnight sun" };
  }
  if (cosine >= 1) {
    return { kind: "polar night" };
  }
  const halfDay = Angle.ofRadians(Math.acos(cosine));
  const sunriseAzimuth = Angle.ofRadians(Math.acos(clamp(declination.sin() / latitude.cos())));
  return { kind: "day", hours: (2 * halfDay.degrees) / 15, sunriseAzimuth };
}

// Local solar time as hours and minutes, for an hour angle between -180 and 180 degrees.
export function solarTime(hourAngle: Angle): string {
  const minutes = Math.floor((12 + hourAngle.degrees / 15) * 60 + 0.5);
  return `${String(Math.floor(minutes / 60)).padStart(2, "0")}:${String(minutes % 60).padStart(2, "0")}`;
}
