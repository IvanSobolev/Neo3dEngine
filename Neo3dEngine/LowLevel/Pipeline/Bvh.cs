using System.Runtime.CompilerServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// Called by <see cref="Bvh.Traverse"/> for every primitive whose box the ray reaches. Implemented by
/// structs, so the call is devirtualized. Returns true and lowers <c>hit.Distance</c> for a closer hit.
/// </summary>
internal interface IBvhVisitor
{
    bool Visit(int primitive, in Ray ray, ref RayHit hit);
}

/// <summary>
/// Bounding volume hierarchy over primitives given by their boxes (binned SAH build, flat node array).
/// Used twice, like Vulkan acceleration structures: per mesh over its triangles in local space (BLAS),
/// and per frame over the scene's objects in world space (TLAS).
/// Build on one thread; <see cref="Traverse"/> is read-only and safe to call concurrently.
/// </summary>
internal sealed class Bvh
{
    private struct Node
    {
        public Aabb Bounds;
        /// <summary>Leaf: index of the first entry in <see cref="_order"/>; inner node: index of the left child (right = +1).</summary>
        public int LeftOrFirst;
        /// <summary>Number of primitives in a leaf; 0 for inner nodes.</summary>
        public int Count;
    }

    private const int BinCount = 12;
    private const int MaxLeafSize = 4;
    private const int MaxDepth = 60;          // traversal stack is 64 deep
    private const float TraversalCost = 1f;   // relative to one primitive test

    private Node[] _nodes = [];
    private int[] _order = [];
    private Aabb[] _bounds = [];
    private Vector3[] _centroids = [];
    private int _nodeCount;

    public int PrimitiveCount { get; private set; }
    public Aabb Bounds => _nodeCount > 0 ? _nodes[0].Bounds : Aabb.Empty;

    /// <summary>(Re)builds over <paramref name="count"/> primitive boxes. Reuses its arrays when they are big enough.</summary>
    public void Build(ReadOnlySpan<Aabb> bounds)
    {
        int count = bounds.Length;
        PrimitiveCount = count;
        _nodeCount = 0;
        if (count == 0) return;

        if (_order.Length < count)
        {
            _order = new int[count];
            _bounds = new Aabb[count];
            _centroids = new Vector3[count];
            _nodes = new Node[2 * count - 1];
        }

        for (int i = 0; i < count; i++)
        {
            _order[i] = i;
            _bounds[i] = bounds[i];
            _centroids[i] = bounds[i].Center;
        }

        _nodeCount = 1;
        _nodes[0] = new Node { LeftOrFirst = 0, Count = count };
        Subdivide(0, 0);
    }

    private void Subdivide(int nodeIndex, int depth)
    {
        ref Node node = ref _nodes[nodeIndex];
        int first = node.LeftOrFirst, count = node.Count;

        Aabb box = Aabb.Empty, centroidBox = Aabb.Empty;
        for (int i = first; i < first + count; i++)
        {
            box.Grow(in _bounds[_order[i]]);
            centroidBox.Grow(_centroids[_order[i]]);
        }
        node.Bounds = box;

        if (count <= MaxLeafSize / 2 || depth >= MaxDepth) return;
        if (!FindSplit(first, count, in centroidBox, out int axis, out float splitPos, out float splitCost)) return;

        // Split only if it is cheaper than testing every primitive of the leaf.
        float leafCost = count;
        if (count <= MaxLeafSize && splitCost >= leafCost) return;

        // Partition primitives by centroid.
        int i0 = first, i1 = first + count - 1;
        while (i0 <= i1)
        {
            if (Axis(_centroids[_order[i0]], axis) < splitPos)
            {
                i0++;
            }
            else
            {
                (_order[i0], _order[i1]) = (_order[i1], _order[i0]);
                i1--;
            }
        }

        int leftCount = i0 - first;
        if (leftCount == 0 || leftCount == count) leftCount = count / 2;   // degenerate: split by count

        int left = _nodeCount;
        _nodeCount += 2;
        _nodes[left] = new Node { LeftOrFirst = first, Count = leftCount };
        _nodes[left + 1] = new Node { LeftOrFirst = first + leftCount, Count = count - leftCount };
        node.LeftOrFirst = left;
        node.Count = 0;

        Subdivide(left, depth + 1);
        Subdivide(left + 1, depth + 1);
    }

    /// <summary>Binned surface area heuristic over the axis with the widest centroid spread.</summary>
    private bool FindSplit(int first, int count, in Aabb centroidBox, out int axis, out float splitPos, out float cost)
    {
        Vector3 extent = centroidBox.Size;
        axis = extent.X >= extent.Y && extent.X >= extent.Z ? 0 : extent.Y >= extent.Z ? 1 : 2;
        float min = Axis(centroidBox.Min, axis), size = Axis(extent, axis);
        splitPos = 0f;
        cost = float.PositiveInfinity;
        if (!(size > 1e-12f)) return false;

        Span<Aabb> binBounds = stackalloc Aabb[BinCount];
        Span<int> binCounts = stackalloc int[BinCount];
        for (int b = 0; b < BinCount; b++) binBounds[b] = Aabb.Empty;

        float scale = BinCount / size;
        for (int i = first; i < first + count; i++)
        {
            int p = _order[i];
            int b = Math.Min(BinCount - 1, (int)((Axis(_centroids[p], axis) - min) * scale));
            binCounts[b]++;
            binBounds[b].Grow(in _bounds[p]);
        }

        // Sweep: area/count of everything left of and right of each bin boundary.
        Span<float> leftArea = stackalloc float[BinCount - 1];
        Span<int> leftCounts = stackalloc int[BinCount - 1];
        Aabb acc = Aabb.Empty;
        int sum = 0;
        for (int b = 0; b < BinCount - 1; b++)
        {
            acc.Grow(in binBounds[b]);
            sum += binCounts[b];
            leftArea[b] = acc.HalfArea;
            leftCounts[b] = sum;
        }

        acc = Aabb.Empty;
        sum = 0;
        float parentArea = 0f;
        for (int b = BinCount - 1; b > 0; b--)
        {
            acc.Grow(in binBounds[b]);
            sum += binCounts[b];
            int l = leftCounts[b - 1];
            if (l == 0 || sum == 0) continue;
            float c = leftArea[b - 1] * l + acc.HalfArea * sum;
            if (c < cost)
            {
                cost = c;
                splitPos = min + b / scale;
            }
        }

        if (float.IsPositiveInfinity(cost)) return false;
        Aabb parent = Aabb.Empty;
        for (int b = 0; b < BinCount; b++) parent.Grow(in binBounds[b]);
        parentArea = parent.HalfArea;
        cost = TraversalCost + (parentArea > 0f ? cost / parentArea : 0f);
        return true;
    }

    /// <summary>
    /// Visits the primitives the ray may hit, nearest boxes first. <paramref name="anyHit"/>: stop at the
    /// first primitive the visitor accepts (shadow rays). Returns true if any visit returned true.
    /// </summary>
    public bool Traverse<TVisitor>(in Ray ray, ref RayHit hit, ref TVisitor visitor, bool anyHit)
        where TVisitor : struct, IBvhVisitor
    {
        if (_nodeCount == 0) return false;

        Vector3 origin = ray.RayStart;
        Vector3 invDir = Aabb.SafeInverse(ray.RayDirection);
        Node[] nodes = _nodes;
        int[] order = _order;

        if (float.IsPositiveInfinity(nodes[0].Bounds.IntersectRay(origin, invDir, hit.Distance))) return false;

        // Node index + its entry distance: a far node is skipped if a nearer hit was found meanwhile.
        Span<int> stack = stackalloc int[64];
        Span<float> entry = stackalloc float[64];
        int top = 0;
        stack[top] = 0;
        entry[top++] = 0f;
        bool found = false;

        while (top > 0)
        {
            top--;
            if (entry[top] >= hit.Distance) continue;
            ref readonly Node node = ref nodes[stack[top]];

            if (node.Count > 0)
            {
                for (int i = node.LeftOrFirst; i < node.LeftOrFirst + node.Count; i++)
                {
                    if (visitor.Visit(order[i], in ray, ref hit))
                    {
                        found = true;
                        if (anyHit) return true;
                    }
                }
                continue;
            }

            int left = node.LeftOrFirst;
            float tLeft = nodes[left].Bounds.IntersectRay(origin, invDir, hit.Distance);
            float tRight = nodes[left + 1].Bounds.IntersectRay(origin, invDir, hit.Distance);
            bool hitLeft = !float.IsPositiveInfinity(tLeft), hitRight = !float.IsPositiveInfinity(tRight);

            // Push the far child first, so the near one is popped (and can shrink hit.Distance) first.
            if (hitLeft && hitRight)
            {
                if (tLeft <= tRight) { Push(stack, entry, ref top, left + 1, tRight); Push(stack, entry, ref top, left, tLeft); }
                else { Push(stack, entry, ref top, left, tLeft); Push(stack, entry, ref top, left + 1, tRight); }
            }
            else if (hitLeft) Push(stack, entry, ref top, left, tLeft);
            else if (hitRight) Push(stack, entry, ref top, left + 1, tRight);
        }

        return found;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Push(Span<int> stack, Span<float> entry, ref int top, int node, float distance)
    {
        stack[top] = node;
        entry[top++] = distance;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Axis(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;
}
