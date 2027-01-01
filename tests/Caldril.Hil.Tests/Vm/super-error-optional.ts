// spec: TS-CLASS-028(5)
class AppError extends Error { show(): string { return super.toString?.(); } }
console.log(new AppError("x").show());
// > Error: x
