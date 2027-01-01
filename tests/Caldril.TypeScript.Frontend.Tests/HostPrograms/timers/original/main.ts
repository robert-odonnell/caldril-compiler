import { clearInterval, setInterval, setTimeout } from "node:timers";

setTimeout(() => {
    console.log("ready");
    let ticks = 0;
    const repeat = setInterval(() => {
        ticks++;
        console.log(`tick ${ticks}`);
        if (ticks === 2) clearInterval(repeat);
    }, 1);
}, 1);
