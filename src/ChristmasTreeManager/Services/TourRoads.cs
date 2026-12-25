using System.IO.Compression;
using System.Numerics;
using System.Text.Json;

namespace ChristmasTreeManager.Services;

// Local metres, north at the top. Node IDs preserve intersections and grade separation.
internal sealed class TourRoads
{
    internal static readonly Lazy<TourRoads> Region = new(() => new TourRoads());
    private readonly Vector2[] nodes;
    private readonly List<int>?[] next;
    private readonly Dictionary<(int, int), List<(int Id, string Name)>> cells = [];

    internal static Vector2 Position(MapPoint point) =>
        new((float)((point.Lng - 12.54) * 75000), (float)((47.96 - point.Lat) * 111200));

    internal static Vector2 Position(int x, int y) => new(x * .75f, (17000 - y) * 1.112f);

    internal static JsonDocument Read(string name)
    {
        using var source = typeof(TourRoads).Assembly.GetManifestResourceStream(name)!;
        using var zip = new GZipStream(source, CompressionMode.Decompress);
        return JsonDocument.Parse(zip);
    }

    private TourRoads()
    {
        using var data = Read("TourRoads");
        nodes = data.RootElement.GetProperty("nodes").EnumerateArray()
            .Select(p => Position(p[0].GetInt32(), p[1].GetInt32())).ToArray();
        next = new List<int>?[nodes.Length];
        foreach (var way in data.RootElement.GetProperty("ways").EnumerateArray())
        {
            var name = way[0].GetString()!;
            var oneWay = way[1].GetBoolean();
            var previous = -1;
            foreach (var node in way[2].EnumerateArray())
            {
                var id = node.GetInt32();
                var key = Cell(nodes[id]);
                if (!cells.TryGetValue(key, out var group)) cells[key] = group = [];
                group.Add((id, name));
                if (previous >= 0)
                {
                    (next[previous] ??= []).Add(id);
                    if (!oneWay) (next[id] ??= []).Add(previous);
                }
                previous = id;
            }
        }
    }

    private static (int, int) Cell(Vector2 p) => ((int)MathF.Floor(p.X / 100), (int)MathF.Floor(p.Y / 100));

    internal int Nearest(Vector2 point, string street)
    {
        var (x, y) = Cell(point);
        var best = float.MaxValue;
        var found = -1;
        for (var i = x - 1; i <= x + 1; i++)
        for (var j = y - 1; j <= y + 1; j++)
        {
            if (!cells.TryGetValue((i, j), out var group)) continue;
            foreach (var (id, name) in group)
            {
                var d = Vector2.Distance(nodes[id], point);
                if (d > 100) continue;
                if (!name.Equals(street, StringComparison.OrdinalIgnoreCase)) d += 30;
                if (d >= best) continue;
                best = d;
                found = id;
            }
        }
        return found;
    }

    // A* for each consecutive pair. Do not invent a straight line across an unmapped gap.
    internal Vector2[] Path(int start, int end)
    {
        if (start < 0 || end < 0) return [];
        var queue = new PriorityQueue<int, float>();
        var paths = new Dictionary<int, (int Previous, float Distance)> { [start] = (-1, 0) };
        queue.Enqueue(start, 0);
        while (queue.TryDequeue(out var id, out var estimate))
        {
            if (id == end)
            {
                var result = new List<Vector2>();
                for (; id >= 0; id = paths[id].Previous) result.Add(nodes[id]);
                result.Reverse();
                return result.ToArray();
            }
            var distance = paths[id].Distance;
            if (estimate > distance + Vector2.Distance(nodes[id], nodes[end]) || next[id] == null) continue;
            foreach (var to in next[id]!)
            {
                var length = distance + Vector2.Distance(nodes[id], nodes[to]);
                if (paths.TryGetValue(to, out var known) && known.Distance <= length) continue;
                paths[to] = (id, length);
                queue.Enqueue(to, length + Vector2.Distance(nodes[to], nodes[end]));
            }
        }
        return [];
    }
}
