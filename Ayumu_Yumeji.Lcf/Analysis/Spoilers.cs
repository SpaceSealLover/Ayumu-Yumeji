namespace Ayumu_Yumeji.Lcf;

public static class Spoilers
{
    public static bool[] Hidden(MapGraph graph, int from, bool[]? open, int depth)
    {
        int count = graph.Count;
        var hidden = new bool[count];
        if (open == null)
        {
            for (int node = 0; node < count; node++)
                hidden[node] = graph.Distances[node] < 0 || (depth >= 0 && graph.Distances[node] > depth);
            return hidden;
        }
        Array.Fill(hidden, true);
        if (from < 0 || from >= count) return hidden;
        var queue = new Queue<int>();
        hidden[from] = false;
        queue.Enqueue(from);
        while (queue.TryDequeue(out int node))
            foreach (int p in graph.PairsOf(node))
            {
                int other = graph.Pairs[p].Other(node);
                if (!hidden[other] || !graph.Leads(p, node, open)) continue;
                hidden[other] = false;
                queue.Enqueue(other);
            }
        return hidden;
    }
}
