using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Effects = Caldril.TypeScript.Frontend.Binding.Binder.FlowEffects;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// Test the two flow views directly. Reference equality is observable in the
// pinned graph even when both paths yield the same narrowed type.
[Trait("Area", "FrontendRecipes")]
public sealed class BinderFlowRegionTests
{
    private readonly FlowNode before = new(FlowFlags.Start);
    private readonly FlowNode unreachable = new(FlowFlags.Unreachable);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyAnOptionalChainInheritsTheOuterEffects(bool optionalChain)
    {
        var effects = Effects.Pinned;
        var region = new Binder.ExpressionRegion(before, ref effects, optionalChain);
        Assert.Equal(optionalChain ? Effects.Pinned : Effects.None, effects);
        var branch = new FlowNode(FlowFlags.TrueCondition);
        region.Join.Antecedents = new FlowList(branch, null);
        Assert.Same(optionalChain ? branch : before, region.Finish(ref effects, unreachable));
        Assert.Equal(Effects.Pinned, effects);
    }

    [Fact]
    public void NestedSkippedEffectPropagatesWithoutReplacingThePinnedAntecedent()
    {
        var effects = Effects.None;
        var outer = new Binder.ExpressionRegion(before, ref effects, optionalChain: false);
        var inner = new Binder.ExpressionRegion(before, ref effects, optionalChain: false);
        inner.Join.ShortCircuitPaths = new FlowList(new FlowNode(FlowFlags.Assignment), null);
        effects |= Effects.ShortCircuit;
        Assert.Same(inner.Join, inner.Finish(ref effects, unreachable));
        outer.Join.Antecedents = new FlowList(inner.Join, null);
        Assert.Same(outer.Join, outer.Finish(ref effects, unreachable));
        Assert.Same(before, outer.Join.Canonical);
        Assert.Same(before, inner.Join.Canonical);
        Assert.Null(before.CollapsedTo);
        Assert.Equal(Effects.ShortCircuit, effects);
    }

    [Fact]
    public void FreshRegionChoosesItsJoinBeforeRestoringEarlierEffects()
    {
        var effects = Effects.Pinned;
        var region = new Binder.ExpressionRegion(before, ref effects, optionalChain: false);
        effects |= Effects.ShortCircuit;
        region.Join.Antecedents = new FlowList(new FlowNode(FlowFlags.TrueCondition), null);
        Assert.Same(region.Join, region.Finish(ref effects, unreachable));
        Assert.Same(before, region.Join.Canonical);
        Assert.Equal(Effects.Pinned | Effects.ShortCircuit, effects);
    }

    [Fact]
    public void AnOrdinaryEffectKeepsBothBranchesEvenWithAnExtraPath()
    {
        var effects = Effects.None;
        var region = new Binder.ExpressionRegion(before, ref effects, optionalChain: false);
        region.Join.Antecedents = new FlowList(new FlowNode(FlowFlags.Assignment), new FlowList(before, null));
        region.Join.ShortCircuitPaths = new FlowList(new FlowNode(FlowFlags.Call), null);
        effects |= Effects.Pinned | Effects.ShortCircuit;
        Assert.Same(region.Join, region.Finish(ref effects, unreachable));
        Assert.Null(region.Join.CollapsedTo);
    }

    [Fact]
    public void ASkippedEffectAloneCannotCreateANewReachablePath()
    {
        var effects = Effects.ShortCircuit;
        var region = new Binder.ExpressionRegion(before, ref effects, optionalChain: true);
        Assert.Same(before, region.Finish(ref effects, unreachable));
        var noEntry = new Binder.ExpressionRegion(null, ref effects, optionalChain: true);
        noEntry.Join.ShortCircuitPaths = new FlowList(before, null);
        Assert.Null(noEntry.Finish(ref effects, unreachable));
    }

    [Fact]
    public void NoOrdinaryExitReturnsTheSharedUnreachableNode()
    {
        var effects = Effects.None;
        var region = new Binder.ExpressionRegion(before, ref effects, optionalChain: false);
        effects |= Effects.Pinned;
        Assert.Same(unreachable, region.Finish(ref effects, unreachable));
    }
}
