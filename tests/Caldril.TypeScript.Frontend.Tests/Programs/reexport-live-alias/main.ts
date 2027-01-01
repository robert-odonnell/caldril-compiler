// Profile 8.2 and 8.3. Both reads resolve the same binding in counter.ts.
import { reading, tick } from "./public.ts";
console.log(reading);
tick();
console.log(reading);
