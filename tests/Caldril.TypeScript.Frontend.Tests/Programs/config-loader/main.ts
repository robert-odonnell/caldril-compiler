// Reads untrusted JSON into typed settings with assertion functions, and names the path of what is wrong.
class ConfigError extends Error {
  constructor(readonly path: string, message: string, options?: ErrorOptions) {
    super(`${path}: ${message}`, options);
    this.name = "ConfigError";
  }
}

function assertObject(value: unknown, path: string): asserts value is JsonObject {
  if (typeof value !== "object" || value === null || Array.isArray(value)) throw new ConfigError(path, "expected an object");
}

function assertThat(condition: boolean, path: string, message: string): asserts condition {
  if (!condition) throw new ConfigError(path, message);
}

interface Server {
  host: string;
  port: number;
  tls?: { cert: string };
}

interface Settings {
  name: string;
  servers: Server[];
  limits: Record<string, number>;
}

function readServer(value: JsonValue, path: string): Server {
  assertObject(value, path);
  const { host, port = 443, tls } = value;
  assertThat(typeof host === "string", `${path}.host`, "expected text");
  assertThat(typeof port === "number" && Number.isInteger(port), `${path}.port`, "expected a whole number");
  const server: Server = { host, port };
  if (tls !== undefined) {
    assertObject(tls, `${path}.tls`);
    const { cert } = tls;
    assertThat(typeof cert === "string", `${path}.tls.cert`, "expected text");
    server.tls = { cert };
  }
  return server;
}

function load(text: string): Settings {
  let raw: unknown;
  try {
    raw = JSON.parse(text);
  } catch (cause) {
    throw new ConfigError("$", "not JSON", { cause });
  }
  assertObject(raw, "$");
  const empty: JsonObject = {};
  const { name, servers, limits = empty } = raw;
  assertThat(typeof name === "string", "$.name", "expected text");
  assertThat(Array.isArray(servers), "$.servers", "expected a list");
  assertObject(limits, "$.limits");
  const checked: Record<string, number> = {};
  for (const [key, limit] of Object.entries(limits)) {
    assertThat(typeof limit === "number", `$.limits.${key}`, "expected a number");
    checked[key] = limit;
  }
  return { name, servers: servers.map((s: JsonValue, i) => readServer(s, `$.servers[${i}]`)), limits: checked };
}

for (const text of [
  '{"name":"edge","servers":[{"host":"a.test"},{"host":"b.test","port":8443,"tls":{"cert":"b.pem"}}],"limits":{"rps":50}}',
  '{"name":"edge","servers":[{"host":"a.test"},{"host":7}]}',
  '{"name":"edge","servers":{}}',
  '{"name":',
]) {
  try {
    const settings = load(text);
    console.log(settings.name, settings.servers.map(s => `${s.host}:${s.port}${s.tls ? "+" + s.tls.cert : ""}`).join(","), settings.limits["rps"]);
  } catch (error) {
    if (!(error instanceof ConfigError)) throw error;
    console.log(`${error.name} ${error.message}`, error.cause instanceof Error);
  }
}
