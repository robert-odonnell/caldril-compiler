export async function execute<C, R>(context: C, run: (context: C) => Promise<R>): Promise<R> {
  const result = await run(context);
  return result;
}
