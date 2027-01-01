export interface Reading {
  readonly value: number;
  readonly sample: number | null;
  read(): number;
}
