import { Category, StockError, type Product } from "./model.ts";
import { Inventory } from "./inventory.ts";
import { categoryReport, lowStock, money, stockValue } from "./reports.ts";

const inventory = new Inventory();
const catalog: Product[] = [
  { sku: "HW-001", name: "Claw hammer", category: Category.Hardware, unitPrice: 14.99, quantity: 40, reorderLevel: 10 },
  { sku: "HW-002", name: "Screwdriver set", category: Category.Hardware, unitPrice: 24.5, quantity: 12, reorderLevel: 15 },
  { sku: "GD-001", name: "Garden hose", category: Category.Garden, unitPrice: 32, quantity: 8, reorderLevel: 5 },
  { sku: "GD-002", name: "Seed packet", category: Category.Garden, unitPrice: 2.25, quantity: 300, reorderLevel: 50 },
  { sku: "KT-001", name: "Chef knife", category: Category.Kitchen, unitPrice: 49.95, quantity: 6, reorderLevel: 6 },
  { sku: "KT-002", name: "Cutting board", category: Category.Kitchen, unitPrice: 18.75, quantity: 25, reorderLevel: 10 },
  { sku: "TY-001", name: "Kite", category: Category.Toys, unitPrice: 12.4, quantity: 3, reorderLevel: 4 },
];
for (const product of catalog) {
  inventory.add(product);
}
console.log(`stock value: $${money(stockValue(inventory.list()))}`);

const orders: { sku: string; quantity: number }[] = [
  { sku: "HW-001", quantity: 5 },
  { sku: "GD-002", quantity: 120 },
  { sku: "TY-001", quantity: 5 },
  { sku: "KT-001", quantity: 2 },
  { sku: "XX-404", quantity: 1 },
  { sku: "HW-002", quantity: 4 },
];
let revenue = 0;
for (const order of orders) {
  try {
    const amount = inventory.sell(order.sku, order.quantity);
    revenue += amount;
    console.log(`sold ${order.quantity} x ${order.sku} for $${money(amount)}`);
  } catch (e) {
    if (e instanceof StockError) {
      console.log(`order rejected: ${e.message}`);
    } else {
      throw e;
    }
  }
}
console.log(`revenue: $${money(revenue)}`);

inventory.update("TY-001", { discontinued: true });
try {
  inventory.receive("TY-001", 10);
} catch (e) {
  if (e instanceof StockError) {
    console.log(`receive refused for ${e.sku}: ${e.message}`);
  }
}
inventory.receive("HW-002", 20);
const updated = inventory.update("GD-001", { unitPrice: 29.99, name: "Garden hose (25m)" });
console.log(`updated ${updated.sku}: ${updated.name} now $${money(updated.unitPrice)}`);
console.log(`stocktake adjustment for KT-002: ${inventory.adjust("KT-002", 23)}`);

try {
  inventory.add({ sku: "HW-001", name: "Duplicate", category: Category.Hardware, unitPrice: 1, quantity: 1, reorderLevel: 1 });
} catch (e) {
  if (e instanceof Error) {
    console.log(`${e.name}: ${e.message}`);
  }
}

console.log("low stock:");
for (const product of lowStock(inventory)) {
  console.log(`  ${product.sku} ${product.name}: ${product.quantity} left (reorder at ${product.reorderLevel})`);
}
console.log("by category:");
for (const line of categoryReport(inventory)) {
  console.log(`  ${line}`);
}
const moves = inventory.history();
const units = moves.reduce((sum, m) => sum + Math.abs(m.change), 0);
console.log(`${moves.length} movements moving ${units} units; HW-002: ${inventory.history("HW-002").map((m) => `${m.reason} ${m.change}`).join(", ")}`);
console.log(`catalog untouched: ${catalog[0].quantity} hammers listed, ${inventory.find("HW-001").quantity} in stock`);
