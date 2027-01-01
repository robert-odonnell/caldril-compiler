// spec: TS-ARRAY-018(1)
interface Contact { phones: string[] }
function fill<T>(value: T, write: (items: T[]) => void) {
    const data: T[] = [value];
    write(data);
    data.push(value);
}
const contact: Contact = {phones: []};
fill("ext", items => { contact.phones = items; });
console.log(contact.phones.join("/"));
// > ext/ext
