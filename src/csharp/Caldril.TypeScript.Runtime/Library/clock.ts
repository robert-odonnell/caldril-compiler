// spec: CMP-SOURCE-005(7). The host's clock, as "caldril:clock". Needs the "clock"
// grant.
import { ints, Service } from "./service.ts";

const service = new Service(3, -800140359, 3, ["the request is malformed"]);

// Elapsed time from an unspecified origin in whole milliseconds.
export function nowMs(): number {
    return service.request("Reading the clock", 1, ints()).long();
}

// spec: CONTRACT-SERVICE-004(5). UTC milliseconds since the Unix epoch.
export function wallMs(): number {
    return service.request("Reading the wall clock", 2, ints()).long();
}
