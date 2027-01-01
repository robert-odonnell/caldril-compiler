// Profile section 8.7. The generic code of a library that goes through the members of an object knows the object types of its
// own project. Another project that gives it one answers for that: its compiler makes one function that does each operation
// for the objects of its types, and names it here before any other code of the project runs (Lowerer.ObjectTypes.cs).
// An answer is an array with the result, and undefined where the values are none of that project's.
const projects: ((operation: string, given: unknown[]) => unknown[] | undefined)[] = [];

export function describe(project: (operation: string, given: unknown[]) => unknown[] | undefined): void {
    projects.push(project);
}

export function ask(operation: string, given: unknown[]): unknown[] | undefined {
    for (let i = 0; i < projects.length; i++) {
        const project = projects[i];
        const answer = project(operation, given);
        if (answer !== undefined) return answer;
    }
    return undefined;
}
