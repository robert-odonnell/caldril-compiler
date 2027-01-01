// spec: CONTRACT-HOST-004(9)
function main(): void {
    console.log("called");
}

console.log("top");
main();
// > top
// > called
