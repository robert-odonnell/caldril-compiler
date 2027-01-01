using System.Text;
using System.Text.Json;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// Test-only worker for tscheck/collect.py. The subprocess boundary isolates
// timeouts and stack exhaustion without discarding the next project. Only
// project inputs cross this boundary, never the oracle's answers.
public sealed class NativeCheckerTests
{
    [Fact]
    public void CheckProjects()
    {
        if (Environment.GetEnvironmentVariable("RILL_TS_CHECKER_STREAM") != "1")
            Assert.Skip("Run the native checker comparison via tscheck/collect.py.");
        if (!UpstreamCorpus.IsAvailable)
            Assert.Skip(UpstreamCorpus.MissingMessage);
        Exception? failure = null;
        var worker = new Thread(() =>
        {
            try
            {
                using var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
                using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
                while (input.ReadLine() is { } line)
                {
                    string result;
                    try
                    {
                        using var document = JsonDocument.Parse(line);
                        result = JsonSerializer.Serialize(NativeProgram.Check(document.RootElement));
                    }
                    catch (Exception error) when (error is not OutOfMemoryException)
                    {
                        result = JsonSerializer.Serialize(new { error = error.ToString() });
                    }
                    output.WriteLine("CALDRIL " + result);
                }
            }
            catch (Exception error)
            {
                failure = error;
            }
        }, 128 * 1024 * 1024);
        worker.Start();
        worker.Join();
        Assert.Null(failure);
    }
}
