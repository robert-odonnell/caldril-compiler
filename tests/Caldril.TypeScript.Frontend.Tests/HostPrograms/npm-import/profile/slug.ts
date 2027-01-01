export function slugify(title: string): string {
    return title.trim().toLowerCase().split(/\s+/).join("-");
}
