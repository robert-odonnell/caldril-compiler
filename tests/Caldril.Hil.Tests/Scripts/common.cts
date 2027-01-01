// `this` is what `module.exports` is when the file starts.
declare const module: { exports: any };
export const top = this;
export const arrow = () => this;
module.exports = { arrow };
