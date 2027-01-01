// Loaded by tsserver. Use its TypeScript instance, including when VS Code uses
// the workspace's version. No editor API or compiler process lives here.
import * as path from 'node:path';
import type ts from 'typescript/lib/tsserverlibrary';
import type { Library } from './declarations';
import { fileKey, Manifest } from './project';

interface Configuration {
  compiler?: string;
  checkProjects?: boolean;
  projects?: Manifest[];
  libraries?: Library[];
}

function slashes(file: string): string {
  return file.replaceAll('\\', '/');
}

// spec: CMP-SOURCE-005(7). The built-in modules. The runtime's other files are the compiler's own.
const builtIn = ['args', 'clock', 'console', 'fs', 'utf8'];

// spec: CMP-SOURCE-005(7). A binary dependency belongs only to the
// manifest that lists it. Never expose the runtime's private declarations.
function modulePaths(projects: Manifest[], runtime: string, libraries: Library[], manifest: Manifest): ts.MapLike<string[]> {
  const paths: ts.MapLike<string[]> = Object.create(null);
  const published = libraries.find(library => library.module === 'Caldril.TypeScript.Runtime');
  for (const name of builtIn) {
    const declaration = published?.files.find(file => file.path === name + '.ts');
    const file = declaration ? slashes(declaration.source) : `${runtime}/${name}.ts`;
    paths['caldril:' + name] = [file];
    // The earlier spelling still compiles.
    paths[`Caldril.TypeScript.Runtime/${name}.ts`] = [file];
  }
  const modules = new Map<string, Manifest | undefined>();
  for (const project of projects) {
    modules.set(project.module, modules.has(project.module) ? undefined : project);
  }
  for (const [name, project] of modules) {
    if (!project || !name || name.includes('*') || name === 'Caldril.TypeScript.Runtime') continue;
    for (const source of project.sources) {
      const key = name + '/' + slashes(path.relative(project.directory, source));
      paths[key] = [slashes(source)];
      paths[key.replace(/\.ts$/i, '')] = paths[key];
    }
  }
  const references = new Set((manifest.references ?? []).map(fileKey));
  const objects = new Map<string, Library | undefined>();
  for (const library of libraries) {
    if (!references.has(fileKey(library.reference)) || library.module === 'Caldril.TypeScript.Runtime') continue;
    objects.set(library.module, objects.has(library.module) ? undefined : library);
  }
  for (const [name, library] of objects) {
    if (!library || name.includes('*')) continue;
    for (const file of library.files) {
      const key = name + '/' + file.path;
      if (key.includes('*')) continue;
      const target = [slashes(file.source)];
      paths[key] = target;
      paths[key.replace(/\.ts$/i, '')] = target;
      paths[key.replace(/\.ts$/i, '.js')] = target;
      if (key.endsWith('/index.ts')) paths[key.slice(0, -'index.ts'.length - 1)] ??= target;
    }
  }
  return paths;
}

const init: ts.server.PluginModuleFactory = ({ typescript: ts }) => {
  let configure: ((config: Configuration) => void) | undefined;

  function create(info: ts.server.PluginCreateInfo): ts.LanguageService {
    const { project, languageService: original, serverHost: host } = info;
    // A tsconfig that actually includes the file wins. An inferred project
    // can contain both kinds of file, so never change its roots or options.
    if (project.projectKind !== ts.server.ProjectKind.Inferred) return original;

    const services = new Map<Manifest, ts.LanguageService>();
    const owners = new Map<string, Manifest>();
    // Keep the editor spelling for snapshots. A manifest can say C:\ while
    // the open buffer and the language-service request both say c:/.
    const opened = new Map<string, string>();
    let required: string[] = [];
    let runtime = '';
    let profile = '';
    let projects: Manifest[] = [];
    let libraries: Library[] = [];
    const declarations = new Set<string>();

    function reset() {
      for (const service of services.values()) service.dispose();
      services.clear();
      owners.clear();
      opened.clear();
      declarations.clear();
      required = [];
    }

    function load(config: Configuration) {
      reset();
      if (!config.checkProjects || !config.compiler || !config.projects) return;
      const bin = path.dirname(config.compiler);
      const directory = slashes(path.join(bin, 'typescript', 'caldril'));
      profile = directory + '/lib.profile.d.ts';
      runtime = directory + '/Caldril.TypeScript.Runtime';
      required = [config.compiler, profile, slashes(path.join(bin, 'std', 'Caldril.TypeScript.Runtime.rhil'))];
      projects = config.projects;
      libraries = config.libraries ?? [];
      for (const library of libraries)
        for (const file of library.files) declarations.add(fileKey(file.source));
      for (const manifest of config.projects) {
        for (const source of manifest.sources) {
          const key = fileKey(source);
          const previous = owners.get(key);
          if (!previous || previous.directory.length < manifest.directory.length) owners.set(key, manifest);
        }
      }
    }
    load(info.config);
    configure = config => {
      load(config);
      project.refreshDiagnostics();
    };

    function available() {
      return required.length > 0 && required.every(file => host.fileExists(file));
    }

    function checked(file: string) {
      const key = fileKey(file);
      if (!required.length) return false;
      return (owners.has(key) || declarations.has(key) || key.startsWith(fileKey(runtime) + '/') || key === fileKey(profile)) && available();
    }

    // One private program per manifest. For an open file (including another
    // project's source) use tsserver's snapshot so navigation follows edits.
    function serviceFor(file: string): ts.LanguageService {
      const manifest = owners.get(fileKey(file));
      if (!manifest || !available()) return original;
      opened.set(fileKey(file), file);
      const cached = services.get(manifest);
      if (cached) return cached;
      const options: ts.CompilerOptions = {
        noLib: true, types: [], strict: true, noEmit: true, allowImportingTsExtensions: true,
        target: ts.ScriptTarget.ESNext, module: ts.ModuleKind.ESNext,
        moduleResolution: ts.ModuleResolutionKind.Bundler, moduleDetection: ts.ModuleDetectionKind.Force,
        paths: modulePaths(projects, runtime, libraries, manifest),
      };
      const service = ts.createLanguageService({
        getCompilationSettings: () => options,
        getScriptFileNames: () => [profile, ...manifest.sources.map(name => opened.get(fileKey(name)) ?? slashes(name))],
        getCurrentDirectory: () => slashes(manifest.directory),
        getDefaultLibFileName: () => profile,
        useCaseSensitiveFileNames: () => host.useCaseSensitiveFileNames,
        fileExists: name => host.fileExists(name),
        readFile: name => host.readFile(name),
        getScriptVersion(name) {
          const script = project.getScriptInfo(name);
          return script?.isScriptOpen() ? script.getLatestVersion() : String(host.getModifiedTime?.(name)?.getTime());
        },
        getScriptSnapshot(name) {
          const script = project.getScriptInfo(name);
          if (script?.isScriptOpen()) return script.getSnapshot();
          const text = host.readFile(name);
          return text === undefined ? undefined : ts.ScriptSnapshot.fromString(text);
        },
      });
      services.set(manifest, service);
      return service;
    }

    const proxy: ts.LanguageService = {
      ...original,
      getQuickInfoAtPosition: (file, ...args) => serviceFor(file).getQuickInfoAtPosition(file, ...args),
      getCompletionsAtPosition: (file, ...args) => serviceFor(file).getCompletionsAtPosition(file, ...args),
      getCompletionEntryDetails: (file, ...args) => serviceFor(file).getCompletionEntryDetails(file, ...args),
      getDefinitionAtPosition: (file, pos) => serviceFor(file).getDefinitionAtPosition(file, pos),
      getDefinitionAndBoundSpan: (file, pos) => serviceFor(file).getDefinitionAndBoundSpan(file, pos),
      getTypeDefinitionAtPosition: (file, pos) => serviceFor(file).getTypeDefinitionAtPosition(file, pos),
      getSignatureHelpItems: (file, ...args) => serviceFor(file).getSignatureHelpItems(file, ...args),
      getSyntacticDiagnostics: file => checked(file) ? [] : original.getSyntacticDiagnostics(file),
      getSemanticDiagnostics: file => checked(file) ? [] : original.getSemanticDiagnostics(file),
      getSuggestionDiagnostics: file => checked(file) ? [] : original.getSuggestionDiagnostics(file),
      dispose() {
        reset();
        original.dispose();
      },
    };
    // Large files may get a region check before the full set. This hook is
    // present in recent tsservers but is absent from LanguageService's .d.ts.
    type Regional = { getRegionSemanticDiagnostics?(file: string, ranges: unknown): unknown };
    const region = (original as Regional).getRegionSemanticDiagnostics;
    if (region) {
      (proxy as Regional).getRegionSemanticDiagnostics = (file, ranges) =>
        checked(file) ? undefined : region.call(original, file, ranges);
    }
    return proxy;
  }
  return { create, onConfigurationChanged: config => configure?.(config) };
};

export = init;
