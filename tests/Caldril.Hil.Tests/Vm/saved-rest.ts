// spec: TS-FUNCTION-007(29), TS-CLASS-028(3)
function write(logger: Pick<Console, "log">) {
    function change() {
        logger.log = (...values: unknown[]) => console.log("new", values.length);
        console.log("first");
        return 1;
    }
    logger.log(change(), true);
    logger.log(3);
}
write({ log: (...items: unknown[]) => console.log("old", items.length) });
// > first
// > old 2
// > new 1
