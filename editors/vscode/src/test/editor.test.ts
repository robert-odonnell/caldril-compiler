// The extension itself, against the real compiler.
//
// `vscode` exists only inside the editor. What stands in for it here is the part
// the extension uses to show diagnostics and quick fixes, holding what the
// extension hands over, so a test can open and save a file and look at what the
// editor would show.

import assert from 'node:assert/strict';
import * as fs from 'node:fs';
import Module from 'node:module';
import * as os from 'node:os';
import * as path from 'node:path';
import test from 'node:test';

import { requireToolchain, tools } from './built';

class Position {
  constructor(readonly line: number, readonly character: number) {}
}

class Range {
  readonly start: Position;
  readonly end: Position;
  constructor(...at: [Position, Position] | [number, number, number, number]) {
    [this.start, this.end] =
      at.length === 2 ? at : [new Position(at[0], at[1]), new Position(at[2], at[3])];
  }
  isEqual(other: Range): boolean {
    return JSON.stringify(this) === JSON.stringify(other);
  }
}

class Uri {
  readonly scheme = 'file';
  private constructor(readonly fsPath: string) {}
  static file(name: string): Uri {
    return new Uri(name);
  }
}

class Document {
  isDirty = false;
  constructor(readonly uri: Uri, private text: string) {}
  get languageId(): string {
    return this.uri.fsPath.endsWith('.rproj') ? 'caldril-project' : 'typescript';
  }
  getText(): string {
    return this.text;
  }
  setText(text: string): void {
    this.text = text;
    this.isDirty = true;
  }
  positionAt(offset: number): Position {
    const before = this.text.slice(0, offset).split('\n');
    return new Position(before.length - 1, before[before.length - 1].length);
  }
  offsetAt(position: Position): number {
    const lines = this.text.split('\n').slice(0, position.line);
    return lines.reduce((sum, line) => sum + line.length + 1, position.character);
  }
}

class WorkspaceEdit {
  readonly replacements: { uri: Uri; range: Range; text: string }[] = [];
  replace(uri: Uri, range: Range, text: string): void {
    this.replacements.push({ uri, range, text });
  }
}

/** One editor window with a workspace folder open. */
class Editor {
  readonly shown = new Map<string, any[]>();
  readonly documents = new Map<string, Document>();
  readonly settings = new Map<string, unknown>([['toolchainPath', path.dirname(tools.compiler)]]);
  readonly log: string[] = [];
  plugin?: { compiler: string; checkProjects: boolean; projects: { module: string; sources: string[] }[] };
  private readonly listeners = new Map<string, (event: any) => any>();
  private provider: any;

  constructor(readonly folder: string) {
    this.api.workspace.workspaceFolders = [{ uri: Uri.file(folder) }];
  }

  readonly api = {
    Position,
    Range,
    Uri,
    WorkspaceEdit,
    Diagnostic: class {
      constructor(readonly range: Range, readonly message: string, readonly severity: number) {}
    },
    DiagnosticSeverity: { Error: 0, Warning: 1, Information: 2, Hint: 3 },
    DiagnosticRelatedInformation: class {
      constructor(readonly location: unknown, readonly message: string) {}
    },
    Location: class {
      constructor(readonly uri: Uri, readonly range: Range) {}
    },
    CodeAction: class {
      constructor(readonly title: string, readonly kind: unknown) {}
    },
    CodeActionKind: { QuickFix: 'quickfix' },
    extensions: {
      getExtension: (id: string) => {
        assert.equal(id, 'vscode.typescript-language-features');
        return { activate: async () => ({
          getAPI: (version: number) => {
            assert.equal(version, 0);
            return { configurePlugin: (name: string, config: Editor['plugin']) => {
              assert.equal(name, 'caldril-typescript-plugin');
              this.plugin = config;
            } };
          },
        }) };
      },
    },
    commands: { registerCommand: () => ({}) },
    debug: {
      registerDebugConfigurationProvider: () => ({}),
      registerDebugAdapterDescriptorFactory: () => ({}),
      onDidTerminateDebugSession: () => ({}),
    },
    languages: {
      createDiagnosticCollection: () => ({
        clear: () => this.shown.clear(),
        set: (uri: Uri, list: any[]) => this.shown.set(uri.fsPath, list),
        get: (uri: Uri) => this.shown.get(uri.fsPath),
        delete: (uri: Uri) => this.shown.delete(uri.fsPath),
      }),
      registerCodeActionsProvider: (_selector: unknown, provider: unknown) => {
        this.provider = provider;
        return {};
      },
    },
    window: {
      activeTextEditor: undefined,
      createOutputChannel: () => ({
        append: (text: string) => this.log.push(text),
        appendLine: (text: string) => this.log.push(text),
      }),
      onDidChangeActiveTextEditor: this.on('activate'),
    },
    workspace: {
      getConfiguration: () => ({
        get: (name: string, otherwise: unknown) => this.settings.get(name) ?? otherwise,
      }),
      getWorkspaceFolder: () => ({ uri: Uri.file(this.folder) }),
      workspaceFolders: [] as { uri: Uri }[],
      fs: { createDirectory: async () => undefined },
      textDocuments: [] as Document[],
      openTextDocument: async (uri: Uri) => this.document(uri.fsPath),
      findFiles: async () => fs.readdirSync(this.folder).filter(name => name.endsWith('.rproj'))
        .map(name => Uri.file(path.join(this.folder, name))),
      createFileSystemWatcher: () => ({
        onDidCreate: this.on('create'),
        onDidChange: this.on('edit'),
        onDidDelete: this.on('delete'),
      }),
      onDidChangeWorkspaceFolders: this.on('folders'),
      onDidChangeConfiguration: this.on('configuration'),
      onDidOpenTextDocument: this.on('open'),
      onDidChangeTextDocument: this.on('change'),
      onDidSaveTextDocument: this.on('save'),
    },
  };

  private on(name: string): (listener: (event: any) => any) => object {
    return (listener) => {
      this.listeners.set(name, listener);
      return {};
    };
  }

  document(file: string): Document {
    let document = this.documents.get(file);
    if (!document) {
      document = new Document(Uri.file(file), fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
      this.documents.set(file, document);
      this.api.workspace.textDocuments.push(document);
    }
    return document;
  }

  async notify(event: string, file: string): Promise<void> {
    await this.listeners.get(event)!(event === 'configuration'
      ? { affectsConfiguration: (key: string) => key === file }
      : Uri.file(file));
  }

  show(file: string): void {
    const opened = this.documents.has(file);
    const document = this.document(file);
    if (!opened) this.listeners.get('open')!(document);
    this.listeners.get('activate')?.({ document });
  }

  type(file: string, text: string): void {
    const document = this.document(file);
    document.setText(text);
    this.listeners.get('change')!({ document, contentChanges: [{}] });
  }

  async save(file: string): Promise<void> {
    const document = this.document(file);
    fs.writeFileSync(file, document.getText());
    document.isDirty = false;
    await this.listeners.get('save')!(document);
  }

  problems(file: string): any[] {
    return this.shown.get(file) ?? [];
  }

  async quickFixes(file: string, diagnostics = this.problems(file)): Promise<any[]> {
    return await this.provider.provideCodeActions(this.document(file), undefined, { diagnostics });
  }

  /** Makes an edit, as the editor does when someone picks the quick fix. */
  apply(edit: WorkspaceEdit): void {
    for (const [file, document] of this.documents) {
      let text = document.getText();
      const mine = edit.replacements
        .filter((replacement) => replacement.uri.fsPath === file)
        .map(({ range, text: replacement }) => ({
          start: document.offsetAt(range.start),
          end: document.offsetAt(range.end),
          replacement,
        }))
        .sort((a, b) => b.start - a.start);
      for (const { start, end, replacement } of mine) {
        text = text.slice(0, start) + replacement + text.slice(end);
      }
      if (mine.length > 0) {
        this.type(file, text);
      }
    }
  }
}

/** Runs with a project open in a new window. */
async function withProject(
  sources: Record<string, string>,
  run: (editor: Editor, at: (name: string) => string) => Promise<void>,
): Promise<void> {
  const folder = fs.mkdtempSync(path.join(fs.realpathSync(os.tmpdir()), 'caldril-vscode-'));
  const at = (name: string): string => path.join(folder, name);
  for (const [name, text] of Object.entries(sources)) {
    fs.writeFileSync(at(name), text);
  }
  const editor = new Editor(folder);
  // A window of its own: the extension's state is its module's.
  const extensionPath = require.resolve('../extension');
  delete require.cache[extensionPath];
  const load = (Module as any)._load;
  (Module as any)._load = (name: string, ...rest: unknown[]) =>
    name === 'vscode' ? editor.api : load(name, ...rest);
  let extension: any;
  try {
    extension = require(extensionPath);
  } finally {
    (Module as any)._load = load;
  }
  const subscriptions: { dispose?(): unknown }[] = [];
  extension.activate({ subscriptions });
  try {
    await run(editor, at);
  } finally {
    extension.deactivate();
    for (const subscription of subscriptions.reverse()) await subscription?.dispose?.();
    fs.rmSync(folder, { recursive: true, force: true, maxRetries: 4 });
  }
}

async function until<T>(what: string, look: () => T | Promise<T>): Promise<NonNullable<T>> {
  const deadline = Date.now() + 30_000;
  for (;;) {
    const found = await look();
    if (found) {
      return found;
    }
    assert.ok(Date.now() < deadline, `never came: ${what}`);
    await new Promise((resolve) => setTimeout(resolve, 50));
  }
}

const project = 'module: app\nlanguage: typescript\nmain: main.ts\nfiles:\n  main.ts\n  shape.ts\n';
const shape = 'export class Shape { side = 1; }\nexport const unit = 1;\nexport const square = new Shape();\n';
const main = [
  'import { type Shape, unit, square } from "./shape.ts";',
  'var s: Shape = square;',
  'console.log(s.side, "abcd".substr(unit, 2));',
  '',
].join('\n');

test.before(requireToolchain);

test("opening one of a project's files shows the project's errors", async () => {
  // The byte order mark is not part of the text: places count from after it.
  await withProject({ 'app.rproj': project, 'shape.ts': shape, 'main.ts': `\uFEFF${main}` }, async (editor, at) => {
    editor.show(at('shape.ts'));
    const problems = await until('the errors of main.ts', () => editor.shown.get(at('main.ts')));
    assert.deepEqual(
      problems.map((problem) => [problem.code, problem.range.start, problem.range.end, problem.severity]),
      [
        ['RILL0400', new Position(1, 4), new Position(1, 21), 0],
        ['RILL0400', new Position(2, 20), new Position(2, 42), 0],
      ],
    );
    assert.match(problems[1].message, /substr is not in Caldril at level 4/);
    assert.ok(!fs.existsSync(at('app.rmod')), 'a check wrote a module');
  });
});

test('a repair is a quick fix with its own text, and making it clears the error', async () => {
  await withProject({ 'app.rproj': project, 'shape.ts': shape, 'main.ts': main }, async (editor, at) => {
    await editor.save(at('main.ts'));
    const [first, second] = await until('two quick fixes', async () => {
      const found = await editor.quickFixes(at('main.ts'));
      return found.length === 2 ? found : undefined;
    });
    assert.deepEqual([first.title, first.isPreferred], ["Declare with 'let'.", true]);
    assert.deepEqual([second.title, second.isPreferred], ["Use 'slice(start, start + length)'.", false]);
    assert.equal(first.diagnostics[0].code, 'RILL0400');

    editor.apply(second.edit);
    assert.match(editor.document(at('main.ts')).getText(), /"abcd"\.slice\(unit, unit \+ 2\)/);
    assert.deepEqual(await editor.quickFixes(at('main.ts')), [], 'a repair outlived the text it was checked with');

    await editor.save(at('main.ts'));
    assert.deepEqual(editor.problems(at('main.ts')).map((problem) => problem.code), ['RILL0400']);
    const [last] = await until('the other quick fix', async () => {
      const found = await editor.quickFixes(at('main.ts'));
      return found.length === 1 ? found : undefined;
    });
    editor.apply(last.edit);
    await editor.save(at('main.ts'));
    assert.deepEqual(editor.problems(at('main.ts')), []);
  });
});

test('no repair is offered for a file that changed on disk, or beside unsaved changes', async () => {
  await withProject({ 'app.rproj': project, 'shape.ts': shape, 'main.ts': main }, async (editor, at) => {
    await editor.save(at('main.ts'));
    await until('a quick fix', async () => (await editor.quickFixes(at('main.ts'))).length > 0);
    // Changed by another program: the editor reloads it when it is next asked for.
    editor.documents.delete(at('main.ts'));
    fs.writeFileSync(at('main.ts'), `// moved\n${main}`);
    assert.deepEqual(await editor.quickFixes(at('main.ts')), []);

    editor.type(at('shape.ts'), `${shape}// unsaved\n`);
    await editor.save(at('main.ts'));
    assert.equal(editor.problems(at('main.ts')).length, 2);
    await new Promise((resolve) => setTimeout(resolve, 4000));
    assert.deepEqual(await editor.quickFixes(at('main.ts')), []);
  });
});

test("a project file's own error shows at its line, and goes when it is mended", async () => {
  await withProject({ 'app.rproj': project, 'shape.ts': shape, 'main.ts': 'console.log(1);\n' }, async (editor, at) => {
    editor.type(at('app.rproj'), project.replace('  shape.ts', '  shape.js'));
    await editor.save(at('app.rproj'));
    const [problem] = editor.problems(at('app.rproj'));
    assert.match(problem.message, /lists only '\.ts' source files/);
    assert.deepEqual([problem.range.start, problem.range.end], [new Position(5, 2), new Position(5, 10)]);

    editor.type(at('app.rproj'), project);
    await editor.save(at('app.rproj'));
    assert.deepEqual(editor.problems(at('app.rproj')), []);
  });
});

test('what has no place in a source shows on the project', async () => {
  const text = `${project}references:\n  gone.rhil\n`;
  await withProject({ 'app.rproj': text, 'shape.ts': shape, 'main.ts': 'console.log(1);\n' }, async (editor, at) => {
    await editor.save(at('main.ts'));
    assert.match(editor.problems(at('app.rproj'))[0].message, /Cannot read the reference .*gone\.rhil/);
  });
});

test('a TypeScript file of no Caldril project is left alone', async () => {
  await withProject({ 'main.ts': main }, async (editor, at) => {
    editor.show(at('main.ts'));
    await editor.save(at('main.ts'));
    assert.equal(editor.shown.size, 0);
    assert.deepEqual(editor.log, []);

    editor.settings.set('compileOnSave', true);
    await editor.save(at('main.ts'));
    assert.ok(editor.log.length > 0);
  });
});

test('the extension refreshes tsserver membership on edit, rename and settings changes', async () => {
  await withProject({ 'app.rproj': project, 'main.ts': main, 'shape.ts': shape }, async (editor, at) => {
    const initial = await until('plugin configuration', () => editor.plugin);
    assert.equal(initial.compiler, tools.compiler);
    assert.equal(initial.checkProjects, true);
    assert.deepEqual(initial.projects[0].sources, [at('main.ts'), at('shape.ts')]);
    const file = at('app.rproj');
    fs.writeFileSync(file, 'module: Other\nfiles:\n  main.ts\n');
    await editor.notify('edit', file);
    assert.equal(editor.plugin!.projects[0].module, 'Other');
    assert.deepEqual(editor.plugin!.projects[0].sources, [at('main.ts')]);
    fs.renameSync(file, at('app.old'));
    await editor.notify('delete', file);
    assert.deepEqual(editor.plugin!.projects, []);
    fs.renameSync(at('app.old'), at('new.rproj'));
    await editor.notify('create', at('new.rproj'));
    assert.equal(editor.plugin!.projects.length, 1);
    editor.settings.set('checkProjects', false);
    await editor.notify('configuration', 'caldril.checkProjects');
    assert.equal(editor.plugin!.checkProjects, false);
    assert.deepEqual(editor.plugin!.projects, []);
    assert.deepEqual(editor.log, [], 'a watcher ran caldril-compile');
  });
});

test('a saved type mistake gets one Caldril error until the project drops the file', async () => {
  await withProject({
    'app.rproj': project, 'main.ts': 'const wrong: number = "oops";\n', 'shape.ts': shape,
  }, async (editor, at) => {
    await until('plugin configuration', () => editor.plugin);
    await editor.save(at('main.ts'));
    assert.deepEqual(editor.problems(at('main.ts')).map(problem => problem.source), ['caldril']);
    fs.writeFileSync(at('app.rproj'), 'module: app\nlanguage: typescript\nfiles:\n  shape.ts\n');
    await editor.notify('edit', at('app.rproj'));
    assert.deepEqual(editor.problems(at('main.ts')), []);
  });
});
