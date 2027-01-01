// Values are the denominators used in a printed time signature or note length.
export enum NoteValue {
  Whole = 1,
  Half = 2,
  Quarter = 4,
  Eighth = 8,
  Sixteenth = 16,
}

export interface Meter {
  beats: number;
  unit: NoteValue;
}

export interface Note {
  pitch: string;
  value: NoteValue;
  dots?: number;
}

export interface Bar {
  notes: Note[];
  tempo?: number;
}
