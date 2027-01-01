export interface Card { title: string; }
export interface Card { rank: number; }
export function show(value: number): string;
export function show(value: string): string;
export function show(value: number | string): string {
    return typeof value === "string" ? value : "number";
}
