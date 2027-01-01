// excludes: absence that was tested before other code ran
export {};
class Session { user: { name: string } | undefined = { name: "Ada" }; leave() { this.user = undefined; } last() { if (this.user) { this.leave(); return this.user.name; } return "nobody"; } }
try { new Session().last(); } catch (e) { console.log((e as Error).name); }
// > TypeError
