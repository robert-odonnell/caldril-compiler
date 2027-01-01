import { Emitter, ListenerError, forward, type Listener } from "./emitter";

interface Track { readonly title: string; readonly seconds: number }

type PlayerEvents = {
  play: [track: Track];
  progress: [track: Track, position: number];
  stop: [];
  volume: [level: number, muted?: boolean];
};

class Player extends Emitter<PlayerEvents> {
  #current: Track | null = null;

  start(track: Track): void {
    this.#current = track;
    this.emit("play", track);
  }

  seek(position: number): boolean {
    return this.#current !== null && this.emit("progress", this.#current, position);
  }

  halt(): void {
    this.#current = null;
    this.emit("stop");
  }
}

const player = new Player({ maxListeners: 2, onWarning: (message) => console.log("warning:", message) });
const song: Track = { title: "So What", seconds: 545 };

const stopLogging = player.on("play", (track) => console.log("playing", track.title));
player.once("play", ({ seconds }) => console.log("first play,", seconds, "seconds"));
player.on("progress", (track, position) => {
  console.log(`${track.title}: ${((position / track.seconds) * 100).toFixed(1)}%`);
});
player.on("volume", (level, muted = false) => console.log("volume", muted ? "off" : level));

player.start(song);
player.start({ title: "Blue in Green", seconds: 337 });
console.log(player.seek(100), player.listenerCount("play"));
player.emit("volume", 7);
player.emit("volume", 7, true);

stopLogging();
console.log(player.emit("play", song), player.emit("stop"), player.eventNames().sort().join());

const stopped: Listener<[]> = () => console.log("stopped");
const forget = player.on("stop", stopped);
forget();
player.on("stop", stopped);
player.on("stop", stopped);
player.on("stop", () => console.log("really"));
player.halt();
player.off("stop", stopped);
player.halt();
player.off("stop");
console.log(player.listenerCount("stop"), player.seek(5));

player.pause();
player.emit("volume", 1);
player.emit("volume", 2);
console.log("resuming");
player.resume();

const mirror = new Emitter<PlayerEvents>();
mirror.on("volume", (level) => console.log("mirror", level));
const unlink = forward(player, mirror, "volume");
player.emit("volume", 5);
unlink();
player.emit("volume", 6);

player.on("stop", () => { throw new RangeError("no needle"); });
try {
  player.halt();
} catch (error) {
  if (error instanceof ListenerError) console.log(error.name, "/", error.event, "/", error.message, "/", error.cause instanceof RangeError);
}

const pending = player.next("progress");
player.start(song);
player.seek(272.5);
const [track, position] = await pending;
console.log("awaited", track.title, position);
