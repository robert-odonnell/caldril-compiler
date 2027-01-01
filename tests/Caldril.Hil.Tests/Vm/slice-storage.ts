function copy(xs: readonly unknown[]) {
    return xs.slice(-1);
}
const numbers = [1, 2];
const values = copy(numbers);
values.push("end");
console.log(numbers.join(), values.join());
// > 1,2 2,end

class Item { n = 1; }
class Detail extends Item { extra = 2; }
function duplicate(xs: readonly Item[]) {
    return xs.slice();
}
const details = [new Detail()];
const items = duplicate(details);
items.push(new Item());
console.log(items.length, items.at(0) === details.at(0));
// > 2 true
