export interface Cut {
  title: string;
  minutes: number;
  points: number;
}

export interface Segment {
  artist: string;
  mandatory: boolean;
  cuts: Cut[];
}

export const catalogue: Segment[] = [
  {
    artist: "Mare",
    mandatory: true,
    cuts: [
      { title: "Reed (edit)", minutes: 3, points: 5 },
      { title: "Reed (live)", minutes: 6, points: 11 },
    ],
  },
  {
    artist: "Inès",
    mandatory: false,
    cuts: [
      { title: "Retour", minutes: 4, points: 8 },
      { title: "Pont", minutes: 2, points: 3 },
    ],
  },
  {
    artist: "Strand",
    mandatory: false,
    cuts: [
      { title: "Mill", minutes: 3, points: 7 },
      { title: "Flume", minutes: 5, points: 12 },
    ],
  },
  {
    artist: "Choir",
    mandatory: true,
    cuts: [
      { title: "Dawn", minutes: 2, points: 4 },
      { title: "Dusk", minutes: 4, points: 7 },
    ],
  },
  {
    artist: "Vela",
    mandatory: false,
    cuts: [
      { title: "Port", minutes: 1, points: 2 },
      { title: "Sail", minutes: 3, points: 6 },
    ],
  },
  {
    artist: "Grove",
    mandatory: false,
    cuts: [
      { title: "Ash", minutes: 4, points: 8 },
      { title: "Birch", minutes: 3, points: 6 },
    ],
  },
];
