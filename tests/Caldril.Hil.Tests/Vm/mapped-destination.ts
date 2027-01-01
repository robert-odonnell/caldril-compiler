// spec: TS-ASSIGN-007(19)
interface Ticket { priority: number; readonly label: string }
function tickets(): Ticket[] {
    return [1, 2].map(priority => ({ priority, label: "T" + priority }));
}
const original = { priority: 7, label: "first" };
const queue: Ticket[] = [0, 1].map(() => original);
queue[0].priority = 9;
console.log(queue[1].priority, original.priority, tickets()[1].label);
// > 9 9 T2
const edges: number[][] = [0, 1].map(() => []);
edges[0].push(4);
console.log(edges[0][0], edges[1].length);
// > 4 0
