// spec: VM-LAYOUT-011(5), TS-ARRAY-018(1)
interface Entry { readonly name: string; readonly seat: number }
interface List { readonly guests: readonly Entry[] }
function report(list: List) {
    console.log(list.guests.length, list.guests === list.guests);
    for (const guest of list.guests) console.log(guest.name, guest.seat);
}
const guests = [{ name: "Ada", seat: 1 }];
const party = { guests };
report(party);
guests[0].seat = 2;
guests.push({ name: "Grace", seat: 3 });
report(party);
// > 1 true
// > Ada 1
// > 2 true
// > Ada 2
// > Grace 3
