using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// The oracle numbers flow nodes in first-use order. Start with the ordered
// AST attachments, then follow edges in queue order. This preserves sharing
// and cycles without using compiler-specific identities or recursion.
internal static class BoundFlow
{
    public static object Capture(List<Node> nodes, Dictionary<Node, int> indices)
    {
        var ids = new Dictionary<FlowNode, int>();
        var queue = new List<FlowNode>();
        int Id(FlowNode? flow)
        {
            if (flow is null)
                return -1;
            if (ids.TryGetValue(flow, out var index))
                return index;
            index = queue.Count;
            ids.Add(flow, index);
            queue.Add(flow);
            return index;
        }

        List<int> Edges(FlowList? head)
        {
            var result = new List<int>();
            for (var edge = head; edge is not null; edge = edge.Next)
                result.Add(Id(edge.Flow));
            return result;
        }

        var roots = new List<int[]>();
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (node.FlowNode is not null || node.EndFlowNode is not null ||
                node.ReturnFlowNode is not null || node.FallthroughFlowNode is not null)
                roots.Add([i, Id(node.FlowNode), Id(node.EndFlowNode), Id(node.ReturnFlowNode), Id(node.FallthroughFlowNode)]);
        }

        var rows = new List<object[]>();
        for (var i = 0; i < queue.Count; i++)
        {
            var flow = queue[i];
            var antecedent = Id(flow.Antecedent);
            var antecedents = Edges(flow.Antecedents);
            object data = flow.Node switch
            {
                FlowSwitchClauseData clause => new[] { indices[clause.SwitchStatement], clause.ClauseStart, clause.ClauseEnd },
                FlowReduceLabelData label => new object[] { Id(label.Target), Edges(label.Antecedents) },
                null => -1,
                _ => indices[flow.Node],
            };
            rows.Add([(uint)flow.Flags, antecedent, antecedents, data]);
        }
        return new object[] { roots, rows };
    }
}
