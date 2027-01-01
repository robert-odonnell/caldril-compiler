using System.Text.Json;
using Caldril.Rmod;

namespace Caldril.Compiler.Tests.Contracts;

public sealed class IntrinsicLifecycleTests
{
    // The VM-internal handlers: the module state pair the TypeScript compiler emits, and the
    // turn-taking await that its awaits lower to.
    private static readonly HashSet<int> legacyInternalIds =
        [(int)IntrinsicId.ModuleState, (int)IntrinsicId.ModuleStatePublish,
            (int)IntrinsicId.FiberAwaitTurn];
    // Direct world intrinsics, integer-addressed ports, direct callable spawn,
    // manifest-less spawn, handlers no compiler emitted (explicit collection
    // among them), the sentinel i32 parse, the host request inbox, and what only the Caldril language
    // called (its printing, boxes, Result, 64-bit scalars and module constants): identities stay reserved (INTRINSIC-005) and the VM verifier
    // rejects calls to them.
    private static readonly HashSet<int> retiredIds =
    [
        1, 3, 4, 5, 6, 8, 10, 14, 15, 16, 17, 18, 19, 22, 24, 25, 26, 27,
        28, 29, 30, 31, 32, 33, 34, 35, 38, 39, 41, 42, 43, 44, 52, 53, 55, 57,
        58, 59, 60, 61, 64, 65, 66, 67, 68, 69, 71, 72, 73, 74, 75, 76, 77, 78, 79,
        80, 81, 82, 87, 88, 91, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112,
        113, 114, 116, 120, 130, 133, 134, 135, 136, 141, 142, 143, 163, 199, 200, 201, 202, 208, 209, 211,
        212, 263
    ];
    private const int LastId = (int)IntrinsicId.LayoutWrite;
    private const int PublicPreludeCount = 148;
    // The identities up to the last, but those a wave reserved for another stream and not yet
    // assigned in this build (IntrinsicCatalog.IsUnassigned): no view declares them.
    private static IEnumerable<int> AssignedIds =>
        Enumerable.Range(1, LastId).Where(static id => !IntrinsicCatalog.IsUnassigned(id));
    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    // spec: INTRINSIC-001(1), INTRINSIC-001(2), INTRINSIC-002(1), INTRINSIC-002(3), INTRINSIC-002(4), INTRINSIC-002(5), INTRINSIC-005(2), CMP-CONFORM-008(1)
    [Fact]
    public void StdIntrinsicsV0LedgerCoversEveryCatalogIdExactlyOnce()
    {
        var ledger = ReadLedger();

        Assert.Equal(1, ledger.SchemaVersion);
        Assert.Equal("Std Intrinsics v0", ledger.AbiContract);
        Assert.Equal("generated from caldril-contracts/intrinsics.json", ledger.Status);
        Assert.Equal(1, ledger.CatalogIdRange.First);
        Assert.Equal(LastId, ledger.CatalogIdRange.Last);
        Assert.Equal(PublicPreludeCount, ledger.SurfaceCounts.PublicPrelude);
        Assert.Equal(legacyInternalIds.Count, ledger.SurfaceCounts.LegacyInternal);
        Assert.Equal(retiredIds.Count, ledger.SurfaceCounts.Retired);
        Assert.Equal(AssignedIds, ledger.Entries.Select(static entry => entry.Id));
        Assert.Equal(AssignedIds.Count(), ledger.Entries.Select(static entry => entry.Id).Distinct().Count());
        Assert.Equal(
            Enum.GetValues<IntrinsicId>().Select(static id => (int)id),
            ledger.Entries.Select(static entry => entry.Id));

        foreach (var entry in ledger.Entries)
        {
            var id = (IntrinsicId)entry.Id;
            Assert.True(IntrinsicCatalog.TryGet(id, out var catalog));
            Assert.Equal(id.ToString(), entry.CatalogName);
            Assert.Equal(catalog.RuntimeArity, entry.RuntimeArity);
            if (retiredIds.Contains(entry.Id))
            {
                Assert.Equal("retired", entry.Lifecycle);
                Assert.Equal("retired", entry.Surface);
                Assert.Null(entry.PreludeName);
                Assert.False(string.IsNullOrWhiteSpace(entry.Note));
                continue;
            }
            Assert.Equal("active", entry.Lifecycle);
            if (entry.Surface == "public-prelude")
            {
                Assert.False(string.IsNullOrWhiteSpace(entry.PreludeName));
                Assert.DoesNotContain(entry.Id, legacyInternalIds);
            }
            else
            {
                Assert.True(entry.Surface is "legacy-handler" or "internal-handler");
                Assert.Null(entry.PreludeName);
                Assert.Contains(entry.Id, legacyInternalIds);
            }
            if (entry.ReplacementId is { } replacement)
            {
                Assert.InRange(replacement, 1, LastId);
                Assert.NotEqual(entry.Id, replacement);
            }
        }

        Assert.Equal(
            legacyInternalIds.Order(),
            ledger.Entries
                .Where(static entry => entry.Surface is "legacy-handler" or "internal-handler")
                .Select(static entry => entry.Id)
                .Order());
        Assert.Equal(
            PublicPreludeCount,
            ledger.Entries.Count(static entry => entry.Surface == "public-prelude"));
        var arrayNew = Assert.Single(ledger.Entries, static entry => entry.Id == 23);
        Assert.Equal("ArrayNew", arrayNew.CatalogName);
        Assert.Equal(3, arrayNew.RuntimeArity);
        Assert.Equal("array_new", arrayNew.PreludeName);
    }

    private static LifecycleLedger ReadLedger()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestData", "IntrinsicLifecycle.json");
        var ledger = JsonSerializer.Deserialize<LifecycleLedger>(
            File.ReadAllText(path),
            jsonOptions);
        return Assert.IsType<LifecycleLedger>(ledger);
    }

    private sealed record LifecycleLedger(
        int SchemaVersion,
        string AbiContract,
        string Status,
        CatalogIdRange CatalogIdRange,
        SurfaceCounts SurfaceCounts,
        IReadOnlyList<LifecycleEntry> Entries);

    private sealed record CatalogIdRange(int First, int Last);

    private sealed record SurfaceCounts(int PublicPrelude, int LegacyInternal, int Retired);

    private sealed record LifecycleEntry(
        int Id,
        string CatalogName,
        int RuntimeArity,
        string Lifecycle,
        string Surface,
        string? PreludeName,
        int? ReplacementId,
        string? Note);
}
