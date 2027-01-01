// The Caldril extension: compiling modules, and debugging them at their source.
//
// Both features are thin. The compiler is a process that writes its diagnostics
// as data, and the debugger already serves the Debug Adapter Protocol, so what
// is left is deciding which tool to run, with which arguments, and where to put
// what comes back.

import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';

import { CompilerRun, runCompiler } from './compiler';
import { DeclarationCache, Library } from './declarations';
import { launchArguments } from './debugArguments';
import {
  CompileToolDiagnostic,
  CompileToolFix,
  CompileToolPlace,
  codeOf,
  hasRepairs,
  repairOf,
} from './diagnostics';
import { protocolPipePath, waitForProtocolPipe } from './pipe';
import { fileKey, filesOf, isLibrary, projectsOf, readManifest } from './project';
import {
  CompilerExit,
  Toolchain,
  compileArguments,
  compilerExitText,
  findToolchain,
  fixArguments,
  outputPathFor,
  programKindOf,
} from './toolchain';

let output: vscode.OutputChannel;
let diagnostics: vscode.DiagnosticCollection;

export function activate(context: vscode.ExtensionContext): void {
  output = vscode.window.createOutputChannel('Caldril');
  diagnostics = vscode.languages.createDiagnosticCollection('caldril');
  context.subscriptions.push(output, diagnostics);
  void configureTypeScript(context).catch(error => output.appendLine(String(error)));

  context.subscriptions.push(
    vscode.commands.registerCommand('caldril.compileFile', () => compileActiveFile()),
    vscode.commands.registerCommand('caldril.compileProject', () => compileProject()),
    vscode.commands.registerCommand('caldril.compileWorkspace', () => compileWorkspace()),
    vscode.commands.registerCommand('caldril.showOutput', () => output.show(true)),
  );

  context.subscriptions.push(
    vscode.languages.registerCodeActionsProvider(
      { language: 'typescript', scheme: 'file' },
      new RepairProvider(),
      RepairProvider.metadata,
    ),
    vscode.workspace.onDidChangeTextDocument((event) => {
      const language = event.document.languageId;
      if (event.contentChanges.length > 0 && (language === 'typescript' || language === 'caldril-project')) {
        changes++;
        offers.clear();
      }
    }),
    vscode.workspace.onDidSaveTextDocument((document) => checkProjectsOf(document, true)),
    vscode.workspace.onDidOpenTextDocument(document => checkProjectsOf(document, false)),
  );
  for (const document of vscode.workspace.textDocuments) {
    void checkProjectsOf(document, false);
  }

  context.subscriptions.push(
    vscode.debug.registerDebugConfigurationProvider(
      'caldril',
      new CaldrilConfigurationProvider(),
    ),
    vscode.debug.registerDebugAdapterDescriptorFactory(
      'caldril',
      new CaldrilAdapterFactory(),
    ),
    // The terminal holds what the program printed, so it outlives the session.
    vscode.debug.onDidTerminateDebugSession((session) => keepTerminalOf(session.id)),
  );
}

export function deactivate(): void {
  // The output channel and the diagnostic collection are disposed with the
  // extension's subscriptions. What caldril-compile is still working on is for nobody.
  for (const turn of newest.values()) {
    turn.abort();
  }
}

function settings(): vscode.WorkspaceConfiguration {
  return vscode.workspace.getConfiguration('caldril');
}

function trace(message: string): void {
  if (settings().get<boolean>('trace', false)) {
    output.appendLine(message);
  }
}

function workspaceFolderFor(target: string): string | undefined {
  const folder = vscode.workspace.getWorkspaceFolder(vscode.Uri.file(target));
  if (folder) {
    return folder.uri.fsPath;
  }
  return vscode.workspace.workspaceFolders?.[0]?.uri.fsPath;
}

function toolchain(): Toolchain {
  return findToolchain(
    {
      configuredPath: settings().get<string>('toolchainPath', ''),
      workspaceFolders:
        vscode.workspace.workspaceFolders?.map((folder) => folder.uri.fsPath) ?? [],
      isWindows: process.platform === 'win32',
      searchPath: process.env.PATH?.split(path.delimiter),
      localAppData: process.env.LOCALAPPDATA,
    },
    {
      realpath: candidate => {
        try {
          return fs.realpathSync(candidate);
        } catch {
          return candidate;
        }
      },
      isFile: (candidate) => {
        try {
          return fs.statSync(candidate).isFile();
        } catch {
          return false;
        }
      },
    },
  );
}

interface TypeScriptExtension {
  getAPI(version: 0): { configurePlugin(name: string, configuration: unknown): void } | undefined;
}

// Only the extension searches for tools and enumerates workspace folders.
// configurePlugin also keeps the last configuration for a restarted server.
async function configureTypeScript(context: vscode.ExtensionContext): Promise<void> {
  const extension = vscode.extensions.getExtension<TypeScriptExtension>('vscode.typescript-language-features');
  const api = (await extension?.activate())?.getAPI(0);
  if (!api) return;

  const pattern = '**/*.[rR][pP][rR][oO][jJ]';
  const watcher = vscode.workspace.createFileSystemWatcher('**/*.{[rR][pP][rR][oO][jJ],[rR][hH][iI][lL]}');
  const declarations = new DeclarationCache();
  let generation = 0;
  const update = async () => {
    const turn = ++generation;
    const checkProjects = settings().get<boolean>('checkProjects', true);
    const { compiler, indexer } = toolchain();
    const projects = [];
    const libraries: Library[] = [];
    if (checkProjects && path.isAbsolute(compiler)) {
      const files = await vscode.workspace.findFiles(pattern, '**/node_modules/**');
      for (const { fsPath } of files) {
        if (turn !== generation) return;
        try {
          const project = readManifest(fsPath, await fs.promises.readFile(fsPath, 'utf8'));
          projects.push(project);
          if (reported.has(fsPath) && turn === generation) {
            const kept = new Set([fsPath, ...project.sources].map(fileKey));
            forgetRemovedSources(fsPath, kept);
          }
        } catch {
          // Renamed or removed between discovery and read.
        }
      }
      const references = new Set(projects.flatMap(project => project.references ?? []));
      references.add(path.join(path.dirname(compiler), 'std', 'Caldril.TypeScript.Runtime.rhil'));
      for (const reference of references) {
        if (turn !== generation) return;
        if (!/\.rhil$/i.test(reference)) continue;
        try {
          libraries.push(await declarations.read(indexer, reference));
        } catch {
          // caldril-compile reports missing or damaged objects on the owning manifest.
          // A broken reference must not hide unrelated projects.
        }
      }
    }
    if (turn === generation) {
      api.configurePlugin('caldril-typescript-plugin', { compiler, checkProjects, projects, libraries });
    }
  };
  const refresh = () => update().catch(error => {
    output.appendLine(String(error));
    api.configurePlugin('caldril-typescript-plugin', { checkProjects: false });
  });
  context.subscriptions.push(
    declarations,
    watcher,
    watcher.onDidCreate(refresh),
    watcher.onDidChange(refresh),
    watcher.onDidDelete(uri => {
      const input = uri.fsPath;
      newest.get(input)?.abort();
      newest.delete(input);
      forgetRemovedSources(input, new Set());
      return refresh();
    }),
    vscode.workspace.onDidChangeWorkspaceFolders(refresh),
    vscode.workspace.onDidChangeConfiguration(event => {
      if (event.affectsConfiguration('caldril.toolchainPath') || event.affectsConfiguration('caldril.checkProjects')) {
        for (const turn of newest.values()) turn.abort();
        newest.clear();
        diagnostics.clear();
        reported.clear();
        offers.clear();
        return refresh();
      }
      return undefined;
    }),
    { dispose: () => { generation++; } },
  );
  await refresh();
}

// A manifest edited outside the editor may stop listing a file without
// triggering a save in VS Code. Drop its old Caldril errors as TypeScript resumes.
function forgetRemovedSources(input: string, kept: Set<string>): void {
  const previous = reported.get(input);
  if (!previous) return;
  for (const file of previous) {
    if (!kept.has(fileKey(file))) {
      diagnostics.delete(vscode.Uri.file(file));
      offers.delete(file);
    }
  }
  if (!kept.size) reported.delete(input);
  else reported.set(input, previous.filter(file => kept.has(fileKey(file))));
}

// --- Compiling ---------------------------------------------------------

interface CompileOutcome {
  readonly succeeded: boolean;
  readonly outputPath: string;
}

interface CompileOptions {
  /** Report only through the output channel and the editor's problems. */
  readonly quiet?: boolean;
  /** The module is for the debugger, which reads its variables' names. */
  readonly debug?: boolean;
  /** Report the diagnostics and keep no module. */
  readonly check?: boolean;
}

/** The newest run of each input. An older one no longer reports anything. */
const newest = new Map<string, AbortController>();

/** The files that each input's newest run put diagnostics on. */
const reported = new Map<string, readonly string[]>();

/** Counts the changes to TypeScript sources and projects open in the editor. */
let changes = 0;

async function compile(
  inputPath: string,
  options: CompileOptions = {},
): Promise<CompileOutcome | undefined> {
  // An older check of this input has nothing left to say, and neither do the
  // repairs an older run is still looking for.
  newest.get(inputPath)?.abort();
  const turn = new AbortController();
  newest.set(inputPath, turn);
  const changesBefore = changes;

  const tools = toolchain();
  const folder = workspaceFolderFor(inputPath);
  const library = await isLibrary(inputPath);
  const outputPath = outputPathFor({
    inputPath,
    library,
    outputDirectory: settings().get<string>('outputDirectory', ''),
    workspaceFolder: folder,
  });

  if (!options.check) {
    try {
      await vscode.workspace.fs.createDirectory(
        vscode.Uri.file(path.dirname(outputPath)),
      );
    } catch {
      // The compiler reports a directory it cannot write to; creating it here is
      // only a convenience for a configured output directory that does not exist
      // yet.
    }
  }

  const errorLimit = settings().get<number>('errorLimit', 0);
  let run: CompilerRun;
  try {
    run = await runCompiler({
      compiler: tools.compiler,
      cwd: folder,
      arguments: (scratch) =>
        compileArguments({
          inputPath,
          outputPath: options.check ? path.join(scratch, 'check' + path.extname(outputPath)) : outputPath,
          errorLimit,
          debug: options.debug,
        }),
      // Someone waits for a compile's module, so only a check is stopped midway.
      signal: options.check ? turn.signal : undefined,
    });
  } catch (error) {
    if (turn.signal.aborted) {
      return undefined;
    }
    const message =
      `Could not run the Caldril compiler at '${tools.compiler}'. ` +
      'Set "caldril.toolchainPath" to the directory holding caldril-compile and caldril-debug.';
    output.appendLine(`${message}\n  ${String(error)}`);
    if (!options.quiet) {
      showError(message);
    }
    return undefined;
  }

  trace(`> ${run.commandLine}`);
  if (!turn.signal.aborted) {
    await report(inputPath, run.diagnostics ?? [], turn.signal);
  }

  const succeeded = run.exitCode === CompilerExit.Success;
  const name = path.basename(inputPath);
  if (succeeded) {
    output.appendLine(`${name}: ${options.check ? 'no errors' : `compiled to ${outputPath}`}`);
  } else {
    output.appendLine(`${name}: the compiler ${compilerExitText(run.exitCode)}`);
    output.append(run.stderr);
    if (!options.quiet && run.exitCode !== CompilerExit.CompilationFailed) {
      // A compilation failure already shows in the editor; anything else does
      // not, so it is worth saying out loud.
      showError(`The Caldril compiler ${compilerExitText(run.exitCode)}.`);
    }
  }

  if (run.diagnostics && hasRepairs(run.diagnostics)) {
    // The errors show now. Checking a repair compiles the program again, so
    // the quick fixes follow when caldril-compile has them.
    void findRepairs(inputPath, run.diagnostics, tools, turn.signal, changesBefore);
  }
  return { succeeded, outputPath };
}

function showError(message: string): void {
  void vscode.window.showErrorMessage(message, 'Show Output').then((choice) => {
    if (choice) {
      output.show(true);
    }
  });
}

/** Clears the diagnostics of the files this run speaks for, then sets its own. */
async function report(
  inputPath: string,
  found: readonly CompileToolDiagnostic[],
  signal: AbortSignal,
): Promise<void> {
  const input = path.resolve(inputPath);
  const byFile = new Map<string, vscode.Diagnostic[]>();
  for (const entry of found) {
    const place = await placeOf(entry);
    // One that has no place is about the input as a whole: a reference that
    // cannot be read, say. It shows at the input's start.
    const file = place?.file ?? input;
    const range = place?.range ?? new vscode.Range(0, 0, 0, 0);

    const diagnostic = new vscode.Diagnostic(range, entry.message, severityOf(entry));
    diagnostic.source = 'caldril';
    diagnostic.code = codeOf(entry);
    const related: vscode.DiagnosticRelatedInformation[] = [];
    for (const note of entry.notes ?? []) {
      const at = await placeOf(note);
      related.push(
        new vscode.DiagnosticRelatedInformation(
          new vscode.Location(vscode.Uri.file(at?.file ?? file), at?.range ?? range),
          note.message,
        ),
      );
    }
    if (related.length > 0) {
      diagnostic.relatedInformation = related;
    }
    byFile.set(file, [...(byFile.get(file) ?? []), diagnostic]);
  }

  const covered = [...(await filesOf(input)), ...(reported.get(input) ?? [])];
  if (signal.aborted) {
    return;
  }
  // Everything this run covered starts clean, so that a fixed error
  // disappears rather than lingering.
  for (const file of covered) {
    diagnostics.delete(vscode.Uri.file(file));
    offers.delete(file);
  }
  for (const [file, list] of byFile) {
    diagnostics.set(vscode.Uri.file(file), list);
  }
  reported.set(input, [...byFile.keys()]);
}

/**
 * Where the compiler's offsets are in the editor. They count the characters of
 * the file the compiler read, which is the editor's text unless it has unsaved
 * changes; then the place is as near as the text allows.
 */
async function placeOf(
  place: CompileToolPlace,
): Promise<{ file: string; range: vscode.Range } | undefined> {
  if (place.path === undefined || place.start === undefined) {
    return undefined;
  }
  try {
    const document = await vscode.workspace.openTextDocument(vscode.Uri.file(place.path));
    const end = place.start + Math.max(place.length ?? 0, 1);
    return {
      file: path.resolve(place.path),
      range: new vscode.Range(document.positionAt(place.start), document.positionAt(end)),
    };
  } catch {
    // The file cannot be opened: the compiler may be saying just that.
    return undefined;
  }
}

function severityOf(diagnostic: CompileToolDiagnostic): vscode.DiagnosticSeverity {
  switch (diagnostic.severity) {
    case 'error':
      return vscode.DiagnosticSeverity.Error;
    case 'warning':
      return vscode.DiagnosticSeverity.Warning;
    default:
      return vscode.DiagnosticSeverity.Information;
  }
}

/** Shows a project's errors when one of its files is opened or saved. */
async function checkProjectsOf(document: vscode.TextDocument, saved: boolean): Promise<void> {
  const file = document.uri.fsPath;
  const isProject = document.languageId === 'caldril-project';
  if (document.uri.scheme !== 'file' || (!isProject && document.languageId !== 'typescript')) {
    return;
  }
  const compiles = saved && settings().get<boolean>('compileOnSave', false);
  if (!compiles && !settings().get<boolean>('checkProjects', true)) {
    return;
  }
  const root = vscode.workspace.getWorkspaceFolder(document.uri)?.uri.fsPath ?? path.dirname(file);
  const projects = isProject ? [file] : await projectsOf(file, root);
  const inputs = compiles && projects.length === 0 ? [file] : projects;
  await Promise.all(
    inputs
      .filter((input) => saved || !newest.has(input))
      .map((input) => compile(input, { quiet: true, check: !compiles })),
  );
}

// --- Quick fixes -------------------------------------------------------

/** A repair that caldril-compile checked, for one diagnostic in the editor. */
interface Offer {
  readonly range: vscode.Range;
  readonly message: string;
  readonly repair: CompileToolFix;
  /** The text of each file the repair edits, as caldril-compile checked it. */
  readonly texts: ReadonlyMap<string, string>;
}

/** By the file of the diagnostic. */
const offers = new Map<string, Offer[]>();

/**
 * Asks caldril-compile which repairs hold and offers them. A repair is offered only for
 * the program it was checked with: any change to a source since then drops it.
 */
async function findRepairs(
  inputPath: string,
  found: readonly CompileToolDiagnostic[],
  tools: Toolchain,
  signal: AbortSignal,
  changesBefore: number,
): Promise<void> {
  // The program was read from disk, so a file with unsaved changes in the
  // editor is not the one a repair would be made in.
  const files = new Set(await filesOf(inputPath));
  if (vscode.workspace.textDocuments.some((open) => open.isDirty && files.has(open.uri.fsPath))) {
    return;
  }
  // Read before caldril-compile reads them: if one changes in between, its text is no
  // longer this one when the repair is asked for, and it is not offered.
  const texts = new Map<string, string>();
  for (const edit of found.flatMap((entry) => entry.fixes ?? []).flatMap((fix) => fix.edits)) {
    if (!texts.has(edit.path)) {
      const text = await fs.promises.readFile(edit.path, 'utf8').catch(() => undefined);
      if (text !== undefined) {
        texts.set(edit.path, text.replace(/^\uFEFF/, ''));
      }
    }
  }

  let run: CompilerRun;
  try {
    run = await runCompiler({
      compiler: tools.compiler,
      cwd: workspaceFolderFor(inputPath),
      arguments: () => fixArguments(inputPath),
      signal,
    });
  } catch (error) {
    if (!signal.aborted) {
      output.appendLine(`Could not look for repairs: ${String(error)}`);
    }
    return;
  }
  trace(`> ${run.commandLine}`);

  const additions: [string, Offer][] = [];
  for (const entry of run.diagnostics ?? []) {
    const repair = repairOf(entry);
    const place = repair && (await placeOf(entry));
    if (repair && place && repair.edits.every((edit) => texts.has(edit.path))) {
      additions.push([place.file, { range: place.range, message: entry.message, repair, texts }]);
    }
  }
  if (signal.aborted || changes !== changesBefore) {
    return;
  }
  for (const [file, offer] of additions) {
    offers.set(file, [...(offers.get(file) ?? []), offer]);
  }
  // Setting a file's diagnostics again has the editor ask for its quick fixes.
  for (const file of new Set(additions.map(([name]) => name))) {
    const uri = vscode.Uri.file(file);
    diagnostics.set(uri, diagnostics.get(uri));
  }
}

class RepairProvider implements vscode.CodeActionProvider {
  static readonly metadata = { providedCodeActionKinds: [vscode.CodeActionKind.QuickFix] };

  async provideCodeActions(
    document: vscode.TextDocument,
    _range: vscode.Range,
    context: vscode.CodeActionContext,
  ): Promise<vscode.CodeAction[]> {
    const actions: vscode.CodeAction[] = [];
    for (const diagnostic of context.diagnostics) {
      const offer = offers
        .get(document.uri.fsPath)
        ?.find((entry) => entry.message === diagnostic.message && entry.range.isEqual(diagnostic.range));
      const edit = diagnostic.source === 'caldril' && offer ? await editOf(offer) : undefined;
      if (!offer || !edit) {
        continue;
      }
      const action = new vscode.CodeAction(offer.repair.description, vscode.CodeActionKind.QuickFix);
      action.edit = edit;
      action.diagnostics = [diagnostic];
      // Only the fix may be made without choosing it (CMP-DRIVER-009(2)).
      action.isPreferred = offer.repair.state === 'the-fix';
      actions.push(action);
    }
    return actions;
  }
}

/** The repair as an edit, or nothing when a file is not the one caldril-compile checked. */
async function editOf(offer: Offer): Promise<vscode.WorkspaceEdit | undefined> {
  const edit = new vscode.WorkspaceEdit();
  for (const { path: file, start, length, replacement } of offer.repair.edits) {
    const uri = vscode.Uri.file(file);
    let document: vscode.TextDocument;
    try {
      document = await vscode.workspace.openTextDocument(uri);
    } catch {
      return undefined;
    }
    if (document.getText() !== offer.texts.get(file)) {
      return undefined;
    }
    edit.replace(
      uri,
      new vscode.Range(document.positionAt(start), document.positionAt(start + length)),
      replacement,
    );
  }
  return edit;
}

// --- Commands ----------------------------------------------------------

async function compileActiveFile(): Promise<void> {
  const editor = vscode.window.activeTextEditor;
  if (!editor || editor.document.languageId !== 'typescript') {
    void vscode.window.showInformationMessage('Open a .ts file to compile it.');
    return;
  }
  await editor.document.save();
  await withProgress(`Compiling ${path.basename(editor.document.uri.fsPath)}`, () =>
    compile(editor.document.uri.fsPath),
  );
}

async function compileProject(): Promise<void> {
  const active = vscode.window.activeTextEditor?.document;
  if (active?.languageId === 'caldril-project') {
    await active.save();
    await withProgress(`Compiling ${path.basename(active.uri.fsPath)}`, () =>
      compile(active.uri.fsPath),
    );
    return;
  }

  const project = await pickProject();
  if (project) {
    await withProgress(`Compiling ${path.basename(project)}`, () => compile(project));
  }
}

async function pickProject(): Promise<string | undefined> {
  const found = await vscode.workspace.findFiles('**/*.rproj', '**/node_modules/**');
  if (found.length === 0) {
    void vscode.window.showInformationMessage(
      'No .rproj project was found in this workspace.',
    );
    return undefined;
  }
  if (found.length === 1) {
    return found[0].fsPath;
  }
  const choice = await vscode.window.showQuickPick(
    found.map((uri) => ({
      label: path.basename(uri.fsPath),
      description: vscode.workspace.asRelativePath(uri),
      uri,
    })),
    { placeHolder: 'Which project should be compiled?' },
  );
  return choice?.uri.fsPath;
}

async function compileWorkspace(): Promise<void> {
  const found = await vscode.workspace.findFiles('**/*.rproj', '**/node_modules/**');
  if (found.length === 0) {
    void vscode.window.showInformationMessage(
      'No .rproj project was found in this workspace.',
    );
    return;
  }

  await vscode.window.withProgress(
    { location: vscode.ProgressLocation.Notification, title: 'Compiling TypeScript projects' },
    async (progress) => {
      let failed = 0;
      for (const uri of found) {
        progress.report({ message: path.basename(uri.fsPath) });
        const outcome = await compile(uri.fsPath, { quiet: true });
        if (!outcome?.succeeded) {
          failed++;
        }
      }
      const summary =
        failed === 0
          ? `Compiled ${found.length} project${found.length === 1 ? '' : 's'}.`
          : `${failed} of ${found.length} projects did not compile.`;
      output.appendLine(summary);
      if (failed > 0) {
        void vscode.window.showWarningMessage(summary, 'Show Output').then((choice) => {
          if (choice) {
            output.show(true);
          }
        });
      }
    },
  );
}

async function withProgress<T>(title: string, work: () => Promise<T>): Promise<T> {
  return await vscode.window.withProgress(
    { location: vscode.ProgressLocation.Window, title },
    work,
  );
}

// --- Debugging ---------------------------------------------------------

class CaldrilConfigurationProvider implements vscode.DebugConfigurationProvider {
  /** Fills in a launch for someone who pressed F5 with no launch.json. */
  resolveDebugConfiguration(
    _folder: vscode.WorkspaceFolder | undefined,
    config: vscode.DebugConfiguration,
  ): vscode.DebugConfiguration | undefined {
    if (!config.type && !config.request && !config.name) {
      const active = vscode.window.activeTextEditor;
      if (active?.document.languageId !== 'typescript') {
        return undefined;
      }
      config.type = 'caldril';
      config.name = 'Debug TypeScript file on Caldril';
      config.request = 'launch';
      config.program = '${file}';
      config.allow = ['console'];
    }
    return config;
  }

  /**
   * Compiles the program, when it is named as source, and hands the debugger
   * the module that falls out. Variables such as `${file}` are already
   * substituted by the time this runs, which is why the compile belongs here
   * rather than in the first pass.
   */
  async resolveDebugConfigurationWithSubstitutedVariables(
    _folder: vscode.WorkspaceFolder | undefined,
    config: vscode.DebugConfiguration,
  ): Promise<vscode.DebugConfiguration | undefined | null> {
    const program: string | undefined = config.program;
    if (!program) {
      void vscode.window.showErrorMessage(
        'This Caldril launch configuration names no program.',
      );
      return undefined;
    }

    const kind = programKindOf(program);
    if (kind === undefined) {
      void vscode.window.showErrorMessage(
        `'${path.basename(program)}' is not a program for Caldril: name a .ts source, ` +
          'a .rproj project, or a compiled .rmod module.',
      );
      return undefined;
    }

    if (kind === 'module') {
      return config;
    }
    if (await isLibrary(program)) {
      void vscode.window.showErrorMessage('This library has no main file. Debug a program that references its .rhil object.');
      return undefined;
    }

    const outcome = await withProgress(
      `Compiling ${path.basename(program)}`,
      () => compile(program, { debug: true }),
    );
    if (!outcome) {
      return undefined;
    }
    if (!outcome.succeeded) {
      output.show(true);
      // Returning null cancels the session without a second error dialog: the
      // diagnostics are already on the code that caused this.
      return null;
    }

    return { ...config, program: outcome.outputPath };
  }
}

/** Terminals of the sessions that are running. */
const sessionTerminals = new Map<string, vscode.Terminal>();
/** Terminals of sessions that have ended, kept for their output until the next one starts. */
const endedTerminals = new Set<vscode.Terminal>();

function keepTerminalOf(sessionId: string): void {
  const terminal = sessionTerminals.get(sessionId);
  if (terminal) {
    sessionTerminals.delete(sessionId);
    endedTerminals.add(terminal);
  }
}

function closeEndedTerminals(): void {
  for (const terminal of endedTerminals) {
    terminal.dispose();
  }
  endedTerminals.clear();
}

class CaldrilAdapterFactory implements vscode.DebugAdapterDescriptorFactory {
  async createDebugAdapterDescriptor(
    session: vscode.DebugSession,
  ): Promise<vscode.DebugAdapterDescriptor | undefined> {
    const config = session.configuration;
    const tools = toolchain();

    // A newly linked TypeScript program carries its runtime code. Keep
    // explicitly configured paths for programs using other VM modules.
    const modulePaths = [
      ...settings().get<string[]>('modulePaths', []),
      ...((config.modulePaths as string[] | undefined) ?? []),
    ];

    const cwd = config.cwd ?? workspaceFolderFor(config.program);
    // A terminal is the default because it is the only arrangement in which
    // the program has a console: the protocol takes a pipe of its own and
    // leaves the standard streams alone. The debug console cannot offer that,
    // so choosing it is choosing a program that cannot read input.
    const inTerminal = (config.console ?? 'integratedTerminal') !== 'debugConsole';
    const pipePath = inTerminal ? protocolPipePath(session.id) : undefined;

    const args = launchArguments({
      modulePath: config.program,
      pipePath,
      entry: config.entry,
      modulePaths,
      sourcePaths: config.sourcePaths,
      allow: config.allow,
      stopOnEntry: config.stopOnEntry,
      maxIsolates: config.maxIsolates,
      maxFibers: config.maxFibers,
      maxQueue: config.maxQueue,
      args: config.args,
    });

    trace(`> ${[tools.debugger, ...args].join(' ')}`);

    if (!pipePath) {
      return new vscode.DebugAdapterExecutable(tools.debugger, args, { cwd });
    }

    // Naming the executable as the terminal's shell runs it directly, with
    // these arguments and no shell in between, so nothing has to be quoted
    // and the terminal's own console is the program's.
    closeEndedTerminals();
    const terminal = vscode.window.createTerminal({
      name: `Caldril: ${path.basename(config.program)}`,
      shellPath: tools.debugger,
      shellArgs: args,
      cwd,
    });
    sessionTerminals.set(session.id, terminal);
    terminal.show(true);

    if (!(await waitForProtocolPipe(pipePath))) {
      // The terminal is deliberately left open and shown: when the debugger
      // refuses an invocation it says why there, and that message is the only
      // explanation the user has. Closing it would destroy the answer.
      sessionTerminals.delete(session.id);
      terminal.show(false);
      const message =
        'The Caldril debugger did not start. Its terminal says why — a launch ' +
        'configuration the debugger refuses is the usual reason.';
      output.appendLine(`${message}\n  ${[tools.debugger, ...args].join(' ')}`);
      void vscode.window.showErrorMessage(message, 'Show Output').then((choice) => {
        if (choice) {
          output.show(true);
        }
      });
      return undefined;
    }

    return new vscode.DebugAdapterNamedPipeServer(pipePath);
  }
}
