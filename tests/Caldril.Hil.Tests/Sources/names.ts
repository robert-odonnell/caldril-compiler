// A member or a key that is called what a variable is called does not use that variable.
export function greet(user: { name: string }, given: string | undefined, later: (run: () => string) => void): number {
    let name = given;
    if (name === undefined) return 0;
    later(() => user.name);
    later(() => Object.keys({ name: 1 })[0] ?? "");
    const long = name.length;
    name = "";
    return long;
}

export function changed(given: string | undefined, later: (run: () => void) => void): number {
    let name = given;
    if (name === undefined) return 0;
    later(() => { name = undefined; });
    return name.length;
}
