using static Neo3dEngine.LowLevel.SpirvBuilder;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// Turns the translator's control flow graph (any reducible graph, as the C# compiler emits) into SPIR-V structured
/// control flow:
/// <list type="number">
/// <item>Loops, innermost first: a new header (<c>OpLoopMerge</c>) in front of the old one, one continue block that
/// all back edges go through, one merge block; several exit targets are dispatched from the merge through a selector
/// variable set on the way out.</item>
/// <item>Conditional branches straight to a continue target or loop merge go through a one-instruction trampoline.</item>
/// <item>Every conditional branch gets its own fresh merge block in front of its immediate post-dominator within its
/// loop region (or an unreachable merge when its paths only leave through break/continue/return), innermost first, so
/// no block is ever the merge of two constructs.</item>
/// </list>
/// Returns the blocks in emission order (reverse post-order, then unreachable merge/continue blocks).
/// </summary>
internal static class CfgStructurizer
{
    public static List<IrBlock> Run(IrBlock entry, List<IrBlock> blocks, Func<IrBlock> newBlock, Func<uint> newIntVariable, SpirvBuilder b)
    {
        StructureLoops(entry, newBlock, newIntVariable, b);
        List<IrBlock> loopHeaders = ReversePostOrder(entry).Where(x => x.Continue != null).ToList();
        AddTrampolines(entry, loopHeaders, newBlock);
        AssignSelectionMerges(entry, loopHeaders, newBlock);

        List<IrBlock> order = ReversePostOrder(entry);
        var placed = new HashSet<IrBlock>(order);
        // Unreachable merge/continue blocks are still referenced by merge instructions: emit them last.
        for (int i = 0; i < order.Count; i++)
        {
            foreach (IrBlock? extra in new[] { order[i].Merge, order[i].Continue })
                if (extra != null && placed.Add(extra)) order.Add(extra);
        }
        return order;
    }

    // ---------------------------------------------------------------------------------------------------
    // Loops
    // ---------------------------------------------------------------------------------------------------

    private static void StructureLoops(IrBlock entry, Func<IrBlock> newBlock, Func<uint> newIntVariable, SpirvBuilder b)
    {
        var done = new HashSet<IrBlock>();
        while (true)
        {
            List<IrBlock> rpo = ReversePostOrder(entry);
            var index = rpo.Select((x, i) => (x, i)).ToDictionary(p => p.x, p => p.i);
            Dictionary<IrBlock, List<IrBlock>> preds = Predecessors(rpo);
            Dictionary<IrBlock, IrBlock?> idom = Dominators(rpo, entry, preds);

            var loops = new Dictionary<IrBlock, List<IrBlock>>(); // header → latches
            foreach (IrBlock u in rpo)
            {
                foreach (IrBlock s in u.Successors())
                {
                    if (index[s] > index[u]) continue;
                    if (!Dominates(s, u, idom)) throw new NotSupportedException("irreducible control flow (a jump into the middle of a loop)");
                    if (s.Continue != null) continue; // already structured: C → H'
                    if (!loops.TryGetValue(s, out List<IrBlock>? latches)) loops[s] = latches = [];
                    latches.Add(u);
                }
            }
            loops.Keys.Where(done.Contains).ToList().ForEach(k => loops.Remove(k));
            if (loops.Count == 0) return;

            // Innermost first: the smallest natural loop.
            (IrBlock header, HashSet<IrBlock> body) = loops
                .Select(l => (l.Key, NaturalLoop(l.Key, l.Value, preds)))
                .OrderBy(l => l.Item2.Count)
                .First();
            done.Add(header);
            TransformLoop(header, loops[header], body, preds, newBlock, newIntVariable, b);
        }
    }

    private static void TransformLoop(IrBlock header, List<IrBlock> latches, HashSet<IrBlock> body,
        Dictionary<IrBlock, List<IrBlock>> preds, Func<IrBlock> newBlock, Func<uint> newIntVariable, SpirvBuilder b)
    {
        IrBlock loopHeader = newBlock(), continueBlock = newBlock(), merge = newBlock();

        foreach (IrBlock p in preds[header].Where(p => !body.Contains(p)).ToList()) p.Retarget(header, loopHeader);
        loopHeader.Branch(header);
        foreach (IrBlock latch in latches.Distinct()) latch.Retarget(header, continueBlock);
        continueBlock.Branch(loopHeader);
        body.Add(loopHeader);
        body.Add(continueBlock);

        var exits = new List<(IrBlock From, IrBlock To)>();
        foreach (IrBlock u in body)
            foreach (IrBlock s in u.Successors().Distinct())
                if (!body.Contains(s)) exits.Add((u, s));
        List<IrBlock> targets = exits.Select(e => e.To).Distinct().ToList();

        if (targets.Count == 0) merge.Unreachable();
        else if (targets.Count == 1)
        {
            foreach ((IrBlock from, IrBlock to) in exits) from.Retarget(to, merge);
            merge.Branch(targets[0]);
        }
        else
        {
            // Several ways out: remember which one in a selector, leave through the single merge, then dispatch.
            uint selector = newIntVariable();
            foreach ((IrBlock from, IrBlock to) in exits)
            {
                IrBlock trampoline = newBlock();
                Emit(trampoline.Body, OpStore, selector, b.ConstInt(targets.IndexOf(to)));
                trampoline.Branch(merge);
                from.Retarget(to, trampoline);
            }
            IrBlock dispatch = merge;
            for (int i = 0; i < targets.Count - 1; i++)
            {
                uint value = b.NewId(), equal = b.NewId();
                Emit(dispatch.Body, OpLoad, b.TypeInt(), value, selector);
                Emit(dispatch.Body, OpIEqual, b.TypeBool(), equal, value, b.ConstInt(i));
                IrBlock next = i == targets.Count - 2 ? targets[^1] : newBlock();
                dispatch.Conditional(equal, targets[i], next);
                dispatch = next;
            }
        }

        loopHeader.Merge = merge;
        loopHeader.Continue = continueBlock;
    }

    private static HashSet<IrBlock> NaturalLoop(IrBlock header, List<IrBlock> latches, Dictionary<IrBlock, List<IrBlock>> preds)
    {
        var body = new HashSet<IrBlock> { header };
        var work = new Stack<IrBlock>(latches);
        while (work.Count > 0)
        {
            IrBlock n = work.Pop();
            if (!body.Add(n)) continue;
            if (preds.TryGetValue(n, out List<IrBlock>? ps)) foreach (IrBlock p in ps) work.Push(p);
        }
        return body;
    }

    // ---------------------------------------------------------------------------------------------------
    // Trampolines
    // ---------------------------------------------------------------------------------------------------

    private static void AddTrampolines(IrBlock entry, List<IrBlock> loopHeaders, Func<IrBlock> newBlock)
    {
        var special = new HashSet<IrBlock>();
        foreach (IrBlock h in loopHeaders) { special.Add(h.Continue!); special.Add(h.Merge!); }

        foreach (IrBlock u in ReversePostOrder(entry))
        {
            if (u.Terminator != IrTerminator.Conditional) continue;
            if (special.Contains(u.Target!)) u.Target = Trampoline(u.Target!, newBlock);
            if (special.Contains(u.FalseTarget!)) u.FalseTarget = Trampoline(u.FalseTarget!, newBlock);
        }
    }

    private static IrBlock Trampoline(IrBlock target, Func<IrBlock> newBlock)
    {
        IrBlock t = newBlock();
        t.Branch(target);
        return t;
    }

    // ---------------------------------------------------------------------------------------------------
    // Selections
    // ---------------------------------------------------------------------------------------------------

    private static void AssignSelectionMerges(IrBlock entry, List<IrBlock> loopHeaders, Func<IrBlock> newBlock)
    {
        List<IrBlock> rpo = ReversePostOrder(entry);
        Dictionary<IrBlock, List<IrBlock>> preds = Predecessors(rpo);
        Dictionary<IrBlock, IrBlock?> idom = Dominators(rpo, entry, preds);

        // Loop constructs (SPIR-V definition: dominated by the header, not by the merge) and nesting.
        var constructs = new Dictionary<IrBlock, HashSet<IrBlock>>();
        foreach (IrBlock h in loopHeaders)
        {
            constructs[h] = rpo.Where(n => Dominates(h, n, idom)
                                           && !(rpo.Contains(h.Merge!) && Dominates(h.Merge!, n, idom))).ToHashSet();
        }
        IrBlock? Innermost(IrBlock n, IrBlock? exclude = null) => loopHeaders
            .Where(h => h != exclude && constructs[h].Contains(n))
            .OrderBy(h => constructs[h].Count)
            .FirstOrDefault();

        var innermost = rpo.ToDictionary(n => n, n => Innermost(n));
        var parent = loopHeaders.ToDictionary(h => h, h => Innermost(h, exclude: h));

        var exit = new IrBlock(0); // virtual exit of a region
        var headers = new List<(IrBlock Header, IrBlock Merge)>();

        foreach (IrBlock? region in loopHeaders.Cast<IrBlock?>().Append(null))
        {
            // Region nodes: blocks whose innermost loop is this one (its continue block is an exit), plus each
            // child loop collapsed into its header, whose only successor is the child's merge.
            var nodes = rpo.Where(n => innermost[n] == region && n != region?.Continue).ToList();
            var children = loopHeaders.Where(h => parent[h] == region).ToList();
            nodes.AddRange(children);
            var nodeSet = nodes.ToHashSet();

            IrBlock Map(IrBlock s)
            {
                if (region != null && (s == region.Continue || s == region.Merge)) return exit;
                return nodeSet.Contains(s) ? s : exit;
            }
            IEnumerable<IrBlock> Succ(IrBlock n) => children.Contains(n)
                ? [Map(n.Merge!)]
                : n.Successors().Select(Map).Append(n.Terminator is IrTerminator.Return or IrTerminator.Unreachable ? exit : null!).Where(x => x != null).Distinct();

            // The region graph is acyclic (back edges end at the continue block = exit); the global RPO restricted to
            // it is a topological order.
            var forward = nodes.ToDictionary(n => n, n => Succ(n).Where(s => s != exit).ToList());
            var topo = rpo.Where(nodeSet.Contains).ToList();
            var position = topo.Select((n, i) => (n, i)).ToDictionary(p => p.n, p => p.i);
            var reach = new Dictionary<IrBlock, HashSet<IrBlock>>();
            HashSet<IrBlock> Reach(IrBlock n)
            {
                if (reach.TryGetValue(n, out HashSet<IrBlock>? set)) return set;
                set = [n];
                foreach (IrBlock s in forward[n]) set.UnionWith(Reach(s));
                return reach[n] = set;
            }

            foreach (IrBlock n in topo)
            {
                if (children.Contains(n) || n.Terminator != IrTerminator.Conditional) continue;
                headers.Add((n, FindMerge(n, Reach(n), position, forward, Reach) ?? exit));
            }
        }

        // Innermost (deepest in the dominator tree) first, so inner merges are redirected before outer ones.
        var depth = new Dictionary<IrBlock, int>();
        int Depth(IrBlock n) => depth.TryGetValue(n, out int d) ? d : depth[n] = idom[n] is { } up ? Depth(up) + 1 : 0;
        var newIdom = new Dictionary<IrBlock, IrBlock?>(idom);
        var all = new List<IrBlock>(rpo);

        foreach ((IrBlock header, IrBlock target) in headers.OrderByDescending(h => Depth(h.Header)))
        {
            IrBlock merge = newBlock();
            all.Add(merge);
            header.Merge = merge;
            if (target == exit)
            {
                merge.Unreachable();
                continue;
            }
            merge.Branch(target);
            newIdom[merge] = header;
            foreach (IrBlock u in all)
            {
                if (u == merge || !u.Successors().Contains(target)) continue;
                if (u == header || Dominates(header, u, newIdom)) u.Retarget(target, merge);
            }
        }
    }

    /// <summary>
    /// The merge of a selection header: the first block (topologically) such that no path from the header that avoids
    /// it reaches it or anything after it — paths that leave the region (break, continue, return) do not count. Without
    /// such exits this is the immediate post-dominator; with them the construct stays as small as possible, so an
    /// exiting branch never forces an inner construct to jump to an outer merge. Null: every path leaves the region.
    /// </summary>
    private static IrBlock? FindMerge(IrBlock header, HashSet<IrBlock> reachable, Dictionary<IrBlock, int> position,
        Dictionary<IrBlock, List<IrBlock>> forward, Func<IrBlock, HashSet<IrBlock>> reach)
    {
        foreach (IrBlock candidate in reachable.Where(n => n != header).OrderBy(n => position[n]))
        {
            HashSet<IrBlock> after = reach(candidate);
            var seen = new HashSet<IrBlock> { header };
            var work = new Stack<IrBlock>();
            work.Push(header);
            bool leaks = false;
            while (work.Count > 0 && !leaks)
            {
                foreach (IrBlock s in forward[work.Pop()])
                {
                    if (s == candidate) continue;
                    if (after.Contains(s)) { leaks = true; break; }
                    if (seen.Add(s)) work.Push(s);
                }
            }
            if (!leaks) return candidate;
        }
        return null;
    }

    // ---------------------------------------------------------------------------------------------------
    // Graph helpers
    // ---------------------------------------------------------------------------------------------------

    private static List<IrBlock> ReversePostOrder(IrBlock entry) => ReversePostOrder(entry, n => n.Successors());

    private static List<IrBlock> ReversePostOrder(IrBlock entry, Func<IrBlock, IEnumerable<IrBlock>> successors)
    {
        var post = new List<IrBlock>();
        var seen = new HashSet<IrBlock> { entry };
        var stack = new Stack<(IrBlock Node, IEnumerator<IrBlock> Next)>();
        stack.Push((entry, successors(entry).GetEnumerator()));
        while (stack.Count > 0)
        {
            (IrBlock node, IEnumerator<IrBlock> next) = stack.Peek();
            if (next.MoveNext())
            {
                IrBlock s = next.Current;
                if (seen.Add(s)) stack.Push((s, successors(s).GetEnumerator()));
            }
            else
            {
                post.Add(node);
                stack.Pop();
            }
        }
        post.Reverse();
        return post;
    }

    private static Dictionary<IrBlock, List<IrBlock>> Predecessors(List<IrBlock> blocks)
    {
        var preds = blocks.ToDictionary(n => n, _ => new List<IrBlock>());
        foreach (IrBlock u in blocks)
            foreach (IrBlock s in u.Successors())
                if (preds.TryGetValue(s, out List<IrBlock>? list) && !list.Contains(u)) list.Add(u);
        return preds;
    }

    /// <summary>Immediate dominators (Cooper, Harvey, Kennedy) of the nodes in <paramref name="rpo"/>; the root maps to null.</summary>
    private static Dictionary<IrBlock, IrBlock?> Dominators(List<IrBlock> rpo, IrBlock root, Dictionary<IrBlock, List<IrBlock>> preds)
    {
        var index = new Dictionary<IrBlock, int>();
        for (int i = 0; i < rpo.Count; i++) index[rpo[i]] = i;
        var idom = new Dictionary<IrBlock, IrBlock?> { [root] = root };

        IrBlock Intersect(IrBlock a, IrBlock b)
        {
            while (a != b)
            {
                while (index[a] > index[b]) a = idom[a]!;
                while (index[b] > index[a]) b = idom[b]!;
            }
            return a;
        }

        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (IrBlock n in rpo)
            {
                if (n == root) continue;
                IrBlock? best = null;
                foreach (IrBlock p in preds[n])
                {
                    if (!index.ContainsKey(p) || !idom.ContainsKey(p)) continue;
                    best = best == null ? p : Intersect(p, best);
                }
                if (best != null && (!idom.TryGetValue(n, out IrBlock? old) || old != best))
                {
                    idom[n] = best;
                    changed = true;
                }
            }
        }
        idom[root] = null;
        return idom;
    }

    private static bool Dominates(IrBlock a, IrBlock b, Dictionary<IrBlock, IrBlock?> idom)
    {
        for (IrBlock? n = b; n != null; n = idom.TryGetValue(n, out IrBlock? up) ? up : null)
            if (n == a) return true;
        return false;
    }
}
