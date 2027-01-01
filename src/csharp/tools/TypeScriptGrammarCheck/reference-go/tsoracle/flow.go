package main

import "github.com/microsoft/TypeScript/tsc/internal/ast"

// Number the graph by first use, starting with flow attachments in AST
// preorder. Traversing edges iteratively preserves cycles and shared targets.
func boundFlow(nodes []*ast.Node, indices map[*ast.Node]int) any {
	ids := make(map[*ast.FlowNode]int)
	var queue []*ast.FlowNode
	id := func(flow *ast.FlowNode) int {
		if flow == nil {
			return -1
		}
		if index, ok := ids[flow]; ok {
			return index
		}
		index := len(queue)
		ids[flow] = index
		queue = append(queue, flow)
		return index
	}
	list := func(head *ast.FlowList) []int {
		result := []int{}
		for edge := head; edge != nil; edge = edge.Next {
			result = append(result, id(edge.Flow))
		}
		return result
	}
	nodeIndex := func(node *ast.Node) int {
		if node == nil {
			return -1
		}
		if index, ok := indices[node]; ok {
			return index
		}
		panic("flow references a missing AST node")
	}
	roots := [][]int{}
	for index, node := range nodes {
		var at, end, ret, fall *ast.FlowNode
		if data := node.FlowNodeData(); data != nil {
			at = data.FlowNode
		}
		if data := node.BodyData(); data != nil {
			end = data.EndFlowNode
		}
		switch node.Kind {
		case ast.KindConstructor:
			ret = node.AsConstructorDeclaration().ReturnFlowNode
		case ast.KindFunctionDeclaration:
			ret = node.AsFunctionDeclaration().ReturnFlowNode
		case ast.KindFunctionExpression:
			ret = node.AsFunctionExpression().ReturnFlowNode
		case ast.KindClassStaticBlockDeclaration:
			ret = node.AsClassStaticBlockDeclaration().ReturnFlowNode
		case ast.KindCaseClause, ast.KindDefaultClause:
			fall = node.CaseOrDefaultClauseData().FallthroughFlowNode
		}
		if at != nil || end != nil || ret != nil || fall != nil {
			roots = append(roots, []int{index, id(at), id(end), id(ret), id(fall)})
		}
	}
	rows := [][]any{}
	for i := 0; i < len(queue); i++ {
		flow := queue[i]
		antecedent := id(flow.Antecedent)
		antecedents := list(flow.Antecedents)
		var data any
		switch {
		case flow.Flags&ast.FlowFlagsSwitchClause != 0:
			clause := flow.Node.AsFlowSwitchClauseData()
			data = []int{nodeIndex(clause.SwitchStatement), int(clause.ClauseStart), int(clause.ClauseEnd)}
		case flow.Flags&ast.FlowFlagsReduceLabel != 0:
			label := flow.Node.AsFlowReduceLabelData()
			data = []any{id(label.Target), list(label.Antecedents)}
		default:
			data = nodeIndex(flow.Node)
		}
		rows = append(rows, []any{flow.Flags, antecedent, antecedents, data})
	}
	return []any{roots, rows}
}
