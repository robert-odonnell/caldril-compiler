// excludes: a required member as an optional one
export {};
// Nobody takes the member away here, and whoever gets the object could.
interface Settings { size: number; } interface Options { size?: number; }
export const optional = (settings: Settings): Options => settings; const settings: Settings = { size: 3 }; const options = optional(settings); console.log(options === settings, options.size);
// > true 3
