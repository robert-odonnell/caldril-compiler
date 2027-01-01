export interface Paper {
  district: string;
  count: number;
  prefs: string[];
}

export const papers: Paper[] = [
  { district: "east", count: 6, prefs: ["Ash", "Elm", "Yew"] },
  { district: "east", count: 5, prefs: ["Elm", "Yew"] },
  { district: "east", count: 2, prefs: ["Yew", "Fir", "Elm"] },
  { district: "east", count: 1, prefs: ["Fir", "Yew"] },
  { district: "east", count: 2, prefs: ["Fir"] },
  { district: "east", count: 1, prefs: ["Elm", "Elm"] },
  { district: "west", count: 7, prefs: ["Yew", "Ash"] },
  { district: "west", count: 3, prefs: ["Ash", "Fir"] },
  { district: "west", count: 4, prefs: ["Fir", "Elm", "Ash"] },
  { district: "west", count: 2, prefs: ["Elm", "Ash", "Yew"] },
  { district: "west", count: 1, prefs: [] },
  { district: "west", count: 2, prefs: ["Oak"] },
];
