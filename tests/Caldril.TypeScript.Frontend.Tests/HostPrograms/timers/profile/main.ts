setTimeout(() => {
    console.log("ready");
    let ticks = 0;
    const repeat: number = setInterval(() => {
        ticks++;
        console.log(`tick ${ticks}`);
        if (ticks === 2) clearInterval(repeat);
    }, 1);
}, 1);
