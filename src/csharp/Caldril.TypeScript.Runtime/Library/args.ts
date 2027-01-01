// spec: CMP-SOURCE-005(7). The program's arguments, as "caldril:args". Needs the
// "args" grant.
import { isInteger } from "./math.ts";
import { ints, Service } from "./service.ts";

const service = new Service(4, 1005082872, 2, ["the request is malformed"]);

// How many arguments there are, the program itself included.
export function count(): number {
    return service.request("Counting the program's arguments", 1, ints()).int();
}

// The argument at an index, or undefined when there is none. Index 0 is the program.
export function get(index: number): string | undefined {
    if (!isInteger(index) || index < 0 || index >= count()) return undefined;
    return service.request(`Reading the program's argument ${index}`, 2, ints(index)).text();
}
