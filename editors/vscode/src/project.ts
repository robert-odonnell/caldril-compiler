// Which project a file belongs to.
//
// A `.rproj` file lists its sources. caldril-compile reads it to compile the project; the
// extension reads the list to know which project to check when a file is saved,
// and which files a compile has spoken for. The reading mirrors
// `ProjectManifestParser` in the compiler: `#` comments, unindented keys, and
// under `files:` indented paths, optionally behind a `- `. What is wrong with
// the file is caldril-compile's to say.

import * as fs from 'fs/promises';
import * as path from 'path';

/** tsserver uses slashes even on Windows. Drive letters can differ from VS Code's. */
export function fileKey(file: string): string {
  const slash = file.replaceAll('\\', '/');
  return process.platform === 'win32' || /^[a-z]:\//i.test(slash) ? slash.toLowerCase() : slash;
}

export interface Manifest {
  readonly directory: string;
  readonly module: string;
  readonly sources: readonly string[];
  readonly references?: readonly string[];
}

export function readManifest(projectPath: string, text: string): Manifest {
  const directory = path.dirname(path.resolve(projectPath));
  return {
    directory,
    module: /^module:[ \t]*(.*)$/m.exec(text.replace(/^\uFEFF/, ''))?.[1].trim() ?? '',
    references: listedPaths(projectPath, text, 'references').map(file => file.replace(/\.rmod$/i, '.rhil')),
    sources: projectSources(projectPath, text).filter(file => {
      const relative = path.relative(directory, file);
      return !path.isAbsolute(relative) && !relative.startsWith('..' + path.sep) && /\.ts$/i.test(file);
    }),
  };
}

/** The sources a project lists, in its order, as absolute paths. */
export function projectSources(projectPath: string, text: string): readonly string[] {
  return listedPaths(projectPath, text, 'files');
}

function listedPaths(projectPath: string, text: string, key: 'files' | 'references'): readonly string[] {
  const directory = path.dirname(path.resolve(projectPath));
  const sources: string[] = [];
  let listing = false;
  for (const raw of text.replace(/^\uFEFF/, '').split('\n')) {
    const line = raw.trim();
    if (line.length === 0 || line.startsWith('#')) {
      continue;
    }
    if (!/^\s/.test(raw)) {
      listing = line === key + ':';
      continue;
    }
    const item = line.startsWith('- ') ? line.slice(2).trim() : line;
    if (listing && item.length > 0) {
      // The spelling is portable: a backslash is a separator everywhere.
      sources.push(path.resolve(directory, item.replaceAll('\\', '/')));
    }
  }
  return sources;
}

// spec: CMP-SOURCE-004. Only a manifest with a main file is executable.
export async function isLibrary(input: string): Promise<boolean> {
  if (!/\.rproj$/i.test(input)) return false;
  const text = await fs.readFile(input, 'utf8').catch(() => undefined);
  return text !== undefined && !/^main:[ \t]*\S/m.test(text.replace(/^\uFEFF/, ''));
}

/** The files a compile of this input speaks for: itself, and a project's sources. */
export async function filesOf(inputPath: string): Promise<readonly string[]> {
  const input = path.resolve(inputPath);
  if (path.extname(input).toLowerCase() !== '.rproj') {
    return [input];
  }
  try {
    return [input, ...projectSources(input, await fs.readFile(input, 'utf8'))];
  } catch {
    return [input];
  }
}

/**
 * The projects that list a source, looked for in its directory and the ones
 * above it up to `root`: a project's sources are inside its own directory.
 */
export async function projectsOf(source: string, root: string): Promise<readonly string[]> {
  const file = path.resolve(source);
  const top = path.resolve(root);
  const projects: string[] = [];
  for (let directory = path.dirname(file); ; directory = path.dirname(directory)) {
    const outside = path.relative(top, directory);
    if (outside === '..' || outside.startsWith(`..${path.sep}`) || path.isAbsolute(outside)) {
      return projects;
    }
    const names = await fs.readdir(directory).catch(() => []);
    for (const name of names.filter((entry) => path.extname(entry).toLowerCase() === '.rproj').sort()) {
      const project = path.join(directory, name);
      if ((await filesOf(project)).some(source => fileKey(source) === fileKey(file))) {
        projects.push(project);
      }
    }
    if (directory === top) {
      return projects;
    }
  }
}
