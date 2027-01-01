import { TABLES } from "./data.ts";
import { execute, render } from "./executor.ts";
import { parseQuery } from "./parser.ts";
import { QueryError } from "./tokens.ts";

function run(sql: string): void {
  console.log("> " + sql);
  try {
    const result = execute(parseQuery(sql), TABLES);
    for (const line of render(result)) {
      console.log("  " + line);
    }
    console.log("  (" + String(result.rows.length) + " of " + String(result.scanned) + " rows)");
  } catch (error) {
    if (error instanceof QueryError) {
      console.log("  error: " + error.message + (error.position > 0 ? " at " + String(error.position) : ""));
    } else {
      throw error;
    }
  }
}

run("SELECT name, city FROM employees WHERE dept = 'design' ORDER BY name");
run("select name, salary from employees where salary >= 77000 and not remote = true order by salary desc");
run("SELECT dept, count(*) AS people, avg(salary) AS mean, max(salary) AS top FROM employees GROUP BY dept ORDER BY mean DESC");
run("SELECT city, count(*) AS n FROM employees WHERE name LIKE '%a_' OR city IN ('Brno', 'Split') GROUP BY city ORDER BY n DESC, city LIMIT 3");
run("SELECT count(*), sum(salary), min(name), max(name) FROM employees WHERE (dept = 'sales' OR dept = 'support') AND salary <> 45000");
run("SELECT * FROM empty");
run("SELECT count(*), sum(id) FROM empty");

console.log("-- errors");
run("SELECT name FROM staff");
run("SELECT name, count(*) FROM employees");
run("SELECT name FROM employees WHERE salary > 'high'");
run("SELECT name FROM employees ORDER BY salary");
run("SELECT FROM employees");
run("SELECT name FROM employees WHERE city = 'Split");
