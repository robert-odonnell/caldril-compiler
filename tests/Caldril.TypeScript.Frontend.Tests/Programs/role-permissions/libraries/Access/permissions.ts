export class Permissions<S, Resources extends object> {
  matches<K extends keyof Resources>(kind: K, resource: Resources[K], subject: S,
      condition: (subject: S, resource: Resources[K]) => boolean): boolean {
    return condition(subject, resource);
  }
}
