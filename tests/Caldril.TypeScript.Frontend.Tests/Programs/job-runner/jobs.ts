import { JobError } from "./runner.ts";
import type { Job } from "./runner.ts";

export interface Thumbnail {
  readonly file: string;
  readonly width: number;
  readonly height: number;
  readonly checksum: number;
}

interface ImageFile {
  readonly name: string;
  readonly width: number;
  readonly height: number;
  readonly bytes: number;
}

const LIBRARY: readonly ImageFile[] = [
  { name: "harbour.jpg", width: 4000, height: 3000, bytes: 5200000 },
  { name: "portrait.png", width: 1200, height: 1800, bytes: 2100000 },
  { name: "banner.jpg", width: 6000, height: 1500, bytes: 3900000 },
  { name: "icon.png", width: 64, height: 64, bytes: 4096 },
  { name: "corrupt.jpg", width: 0, height: 0, bytes: 17 },
  { name: "panorama.jpg", width: 12000, height: 2000, bytes: 14500000 },
  { name: "square.png", width: 2048, height: 2048, bytes: 3300000 },
];

async function stat(name: string): Promise<ImageFile> {
  const file = LIBRARY.find((candidate) => candidate.name === name);
  if (file === undefined) {
    throw new JobError(name, "no such file: " + name);
  }
  return file;
}

async function checksum(file: ImageFile): Promise<number> {
  let hash = 17;
  for (const ch of file.name) {
    hash = (hash * 31 + (ch.codePointAt(0) ?? 0)) % 65521;
  }
  return (hash + file.bytes) % 65521;
}

function fit(width: number, height: number, box: number): [number, number] {
  if (width <= box && height <= box) {
    return [width, height];
  }
  const scale = Math.min(box / width, box / height);
  return [Math.max(1, Math.round(width * scale)), Math.max(1, Math.round(height * scale))];
}

async function makeThumbnail(name: string, box: number): Promise<Thumbnail> {
  const file = await stat(name);
  if (file.width === 0 || file.height === 0) {
    throw new JobError(name, "cannot decode " + name);
  }
  const [width, height] = fit(file.width, file.height, box);
  return { file: name, width, height, checksum: await checksum(file) };
}

export function thumbnailJob(name: string, box: number): Job<Thumbnail> {
  const known = LIBRARY.find((candidate) => candidate.name === name);
  return {
    name: "thumb:" + name,
    cost: known === undefined ? 1 : Math.max(1, Math.round(known.bytes / 1000000)),
    run: () => makeThumbnail(name, box),
  };
}

export function fileNames(): string[] {
  return LIBRARY.map((file) => file.name);
}

export async function wordCount(text: string): Promise<number> {
  return text.split(" ").filter((word) => word !== "").length;
}

class Counter {
  private value = 0;

  async increment(by: number): Promise<number> {
    this.value += by;
    return this.value;
  }

  get total(): number {
    return this.value;
  }
}

export function makeCounter(): Counter {
  return new Counter();
}
