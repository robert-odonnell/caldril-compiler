enum Sign { Down = -1, Up = 1 }
let log = "";
for (const item of [Sign.Down, Sign.Up, 0]) {
    switch (item) {
        case Sign.Up: log += "u"; break;
        case Sign.Down: log += "d"; continue;
        default: log += "0";
    }
    log += ".";
}
try { throw log; }
catch (e) { if (typeof e === "string") console.log(e); }
finally { console.log("done"); }
// > du.0.
// > done
