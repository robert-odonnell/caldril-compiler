// The extension asks the installed caldril-index to verify each .rhil. tsserver
// gets ordinary declaration files so definition links open in the editor.
import { execFile } from 'node:child_process';
import * as fs from 'node:fs/promises';
import * as os from 'node:os';
import * as path from 'node:path';
import { promisify } from 'node:util';
import { fileKey } from './project';

export interface Library {
  readonly reference: string;
  readonly module: string;
  readonly files: readonly { path: string; source: string }[];
}

const run = promisify(execFile);

// spec: CMP-SOURCE-005(7). Keep decoded contracts out of the workspace.
// No path supplied by an object is used as a destination on disk.
export class DeclarationCache {
  private root?: Promise<string>;
  private readonly entries = new Map<string, { version: string; value: Promise<Library> }>();

  async read(indexer: string, reference: string): Promise<Library> {
    const info = await fs.stat(reference);
    const key = fileKey(reference);
    const version = [indexer, info.size, info.mtimeMs, info.ctimeMs].join(':');
    const cached = this.entries.get(key);
    if (cached?.version === version) return cached.value;
    const value = this.load(indexer, reference);
    this.entries.set(key, { version, value });
    try {
      return await value;
    } catch (error) {
      if (this.entries.get(key)?.value === value) this.entries.delete(key);
      throw error;
    }
  }

  private async load(indexer: string, reference: string): Promise<Library> {
    this.root ??= fs.mkdtemp(path.join(os.tmpdir(), 'caldril-declarations-'));
    const { stdout } = await run(indexer, ['declarations', reference], { windowsHide: true, maxBuffer: 64 * 1024 * 1024 });
    const library: { module: string; files: { path: string; text: string }[] } = JSON.parse(stdout);
    const output = await fs.mkdtemp(path.join(await this.root, 'library-'));
    const files = [];
    for (const file of library.files) {
      const name = path.posix.basename(file.path, '.ts').replace(/[^a-z0-9_-]/gi, '_').slice(0, 80);
      const source = path.join(output, `${files.length}-${name}.d.ts`);
      await fs.writeFile(source, file.text, { flag: 'wx' });
      files.push({ path: file.path, source });
    }
    return { reference, module: library.module, files };
  }

  async dispose(): Promise<void> {
    if (!this.root) return;
    await Promise.allSettled([...this.entries.values()].map(entry => entry.value));
    await fs.rm(await this.root, { recursive: true, force: true });
  }
}
