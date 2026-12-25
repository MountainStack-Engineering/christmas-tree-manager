using System.Globalization;
using System.Numerics;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using System.Text;
using static ChristmasTreeManager.Services.TourSheet;

namespace ChristmasTreeManager.Services;

internal sealed class TourRouteMap
{
    internal const int Width = 520, Height = 455;
    private sealed record Feature(int Layer, string Name, Vector2[] Points, Vector2 Min, Vector2 Max);
    private static readonly Lazy<List<Feature>> Region = new(Load);
    private static List<Feature> Load()
    {
        using var data = TourRoads.Read("TourMap");
        var features = new List<Feature>();
        foreach (var item in data.RootElement.EnumerateArray())
        {
            var layer = item[0].GetInt32();
            if (layer is 0 or 6) continue;
            var points = new Vector2[item.GetArrayLength() / 2 - 1];
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            var k = 0;
            var x = 0;
            foreach (var coord in item.EnumerateArray())
            {
                if (k++ < 2) continue;
                if (k % 2 == 1) x = coord.GetInt32();
                else
                {
                    var p = TourRoads.Position(x, coord.GetInt32());
                    points[k / 2 - 2] = p;
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }
            }
            features.Add(new(layer, item[1].GetString()!, points, min, max));
        }
        return features;
    }

    private readonly StringBuilder svg = new();
    private readonly List<(Vector2 Center, float HalfWidth, float HalfHeight)> occupied = [];
    private readonly Vector2 origin;
    private readonly float scale;
    private readonly List<(int Number, Vector2 Point)> pins = [];
    private readonly List<Vector2[]> legs = [];
    public List<string> Gaps { get; } = [];
    public bool HasRoute => legs.Count > 0;

    internal TourRouteMap(List<RouteStop> stops)
    {
        var network = TourRoads.Region.Value;
        var last = -1;
        foreach (var stop in stops)
        {
            if (stop.Location == null)
            {
                last = -1;
                continue;
            }
            var point = TourRoads.Position(stop.Location);
            pins.Add((stop.Number, point));
            var current = network.Nearest(point, stop.Street);
            if (last >= 0 && current >= 0)
            {
                var path = network.Path(last, current);
                if (path.Length == 0) Gaps.Add($"{stop.Number - 1}–{stop.Number}");
                else if (path.Length > 1) legs.Add(path);
            }
            if (current < 0) Gaps.Add(stop.Number.ToString());
            last = current;
        }
        var bounds = pins.Select(s => s.Point).Concat(legs.SelectMany(path => path)).ToList();
        var min = bounds.Aggregate(Vector2.Min);
        var max = bounds.Aggregate(Vector2.Max);
        scale = MathF.Min(1.35f, MathF.Min((Width - 68) / (max.X - min.X), (Height - 68) / (max.Y - min.Y)));
        origin = (max + min) / 2 - new Vector2(Width, Height) / (2 * scale);
    }

    private Vector2 Project(Vector2 p) => (p - origin) * scale;
    private static string N(float x) => x.ToString("0.#", CultureInfo.InvariantCulture);
    private static string XY(Vector2 p) => $"{N(p.X)},{N(p.Y)}";
    private static string Points(IEnumerable<Vector2> points) => string.Join(' ', points.Select(XY));
    private void Line(Vector2 a, Vector2 b, string color, float width) =>
        svg.Append($"<path d='M{XY(a)} L{XY(b)}' stroke='{color}' stroke-width='{N(width)}'/>");

    // SVG text depends on fonts installed in the host OS. Use QuestPDF's bundled
    // Lato for all labels, in the same point coordinate system as the vector map.
    private readonly List<(Vector2 Center, string Text, string Color, int Size, float Width)> captions = [];
    private void Label(Vector2 p, string text, string color, int size, float width) =>
        captions.Add((p, text, color, size, width));

    internal void Render(IContainer box)
    {
        var drawing = Draw();
        box.Width(Width).Height(Height).Layers(layers =>
        {
            layers.PrimaryLayer().Svg(drawing).FitWidth();
            foreach (var (p, text, color, size, width) in captions)
                layers.Layer().Unconstrained().TranslateX(p.X - width / 2).TranslateY(p.Y - 6)
                    .Width(width).Height(12).AlignCenter().AlignMiddle().ScaleToFit()
                    .Text(text).FontSize(size).ExtraBold().FontColor(color);
        });
    }

    private bool Reserve(Vector2 p, float w, float h)
    {
        if (p.X - w < 3 || p.Y - h < 3 || p.X + w > Width - 3 || p.Y + h > Height - 3 ||
            occupied.Any(b => MathF.Abs(b.Center.X - p.X) < b.HalfWidth + w && MathF.Abs(b.Center.Y - p.Y) < b.HalfHeight + h))
            return false;
        occupied.Add((p, w, h));
        return true;
    }

    private string Draw()
    {
        svg.Append($"<svg xmlns='http://www.w3.org/2000/svg' width='{Width}' height='{Height}' viewBox='0 0 {Width} {Height}'>");
        svg.Append("<defs><clipPath id='frame'><rect width='520' height='455'/></clipPath></defs><g clip-path='url(#frame)'>");
        svg.Append("<rect width='520' height='455' fill='#F8F7F2'/>");
        var visible = Region.Value.Where(f => f.Max.X >= origin.X && f.Max.Y >= origin.Y &&
            (f.Min.X - origin.X) * scale <= Width && (f.Min.Y - origin.Y) * scale <= Height).ToList();
        foreach (var f in visible)
        {
            if (f.Layer >= 9 || f.Layer == 3 && scale < .19f) continue;
            var geometry = Points(f.Points.Select(Project));
            if (f.Layer <= 3)
            {
                var fill = f.Layer switch { 1 => "#E0EBD9", 2 => "#ADD9E6", _ => "#DAD8D2" };
                svg.Append($"<polygon points='{geometry}' fill='{fill}'/>");
            }
            else
            {
                var (ink, thickness) = f.Layer switch
                {
                    4 => ("#8EC6DA", 1.4f), 5 => ("#98928C", 1f),
                    7 => ("#C4C1BB", Math.Clamp(6 * scale, 1.4f, 5)), _ => ("#CAB393", Math.Clamp(9 * scale, 2.8f, 7))
                };
                svg.Append($"<polyline points='{geometry}' fill='none' stroke='{ink}' stroke-width='{N(thickness)}' stroke-linejoin='round'/>");
                if (f.Layer >= 7 && thickness > 2)
                    svg.Append($"<polyline points='{geometry}' fill='none' stroke='white' stroke-width='{N(thickness - 1.4f)}'/>");
            }
        }
        foreach (var path in legs)
        {
            var pts = path.Select(Project).ToArray();
            svg.Append($"<polyline points='{Points(pts)}' fill='none' stroke='{Red}' stroke-width='3.6' stroke-linecap='round' stroke-linejoin='round'/>");
            float length = 30;
            for (int i = 1; i < pts.Length; i++)
            {
                var delta = pts[i] - pts[i - 1];
                length += delta.Length();
                if (length < 66 || delta.LengthSquared() < .01f) continue;
                var dir = Vector2.Normalize(delta);
                var normal = new Vector2(-dir.Y, dir.X);
                var tip = pts[i];
                svg.Append($"<polygon points='{XY(tip)} {XY(tip - dir * 9 + normal * 5)} {XY(tip - dir * 9 - normal * 5)}' fill='{Red}'/>");
                length = 0;
            }
        }

        occupied.Add((new(Width - 17, 22), 17, 22));
        occupied.Add((new(55, Height - 14), 55, 14));
        MarkStops();
        // Keep road labels clear of the route, including the direction arrows.
        foreach (var path in legs)
            foreach (var point in path) occupied.Add((Project(point), 5, 5));
        var names = new HashSet<string>();
        foreach (var f in visible.Where(f => f.Name.Length > 0).OrderByDescending(f => f.Layer).ThenByDescending(f => f.Points.Length))
        {
            if (names.Contains(f.Name) || f.Name.Length > 26 || f.Layer < 9 && scale < .1f) continue;
            var p = Project(f.Points[f.Points.Length / 2]);
            var w = f.Name.Length * 2.6f + 3;
            if (!Reserve(p, w, 7)) continue;
            names.Add(f.Name);
            svg.Append($"<rect x='{N(p.X-w)}' y='{N(p.Y-6)}' width='{N(2*w)}' height='12' rx='2' fill='white' fill-opacity='.87'/>");
            Label(p, f.Name, "#515455", 9, 2 * w);
        }
        var metres = new[] { 10, 20, 50, 100, 200, 500, 1000, 2000, 5000 }.LastOrDefault(m => m * scale <= 85);
        var end = new Vector2(12 + metres * scale, Height - 8);
        svg.Append("<rect x='4' y='429' width='102' height='23' rx='3' fill='white'/><rect x='490' y='4' width='26' height='37' rx='3' fill='white'/>");
        Line(new(12, end.Y), end, Ink, 1.6f);
        Label(new(55, Height - 17), $"{metres} m", Ink, 9, 90);
        Label(new(503, 12), "N", Ink, 10, 20);
        svg.Append("<path d='M503 19 L510 36 L503 32 L496 36 Z' fill='#241F1E'/></g></svg>");
        return svg.ToString();
    }

    private void MarkStops()
    {
        var labels = new List<(Vector2 Position, string Text, float Width, string Color)>();
        for (var i = 0; i < pins.Count; i++)
        {
            var (first, point) = pins[i];
            var p = Project(point);
            var start = i;
            // Group only consecutive list numbers. Never bridge a missing or unrelated stop.
            while (i + 1 < pins.Count && pins[i + 1].Number == pins[i].Number + 1 &&
                Vector2.Distance(Project(pins[i + 1].Point), p) < 14) i++;
            var text = i == start ? first.ToString() : $"{first}–{pins[i].Number}";
            var w = Math.Max(10, text.Length * 3.2f + 4);
            var center = p;
            for (var radius = 0; ; radius += 12)
            {
                var count = Math.Max(1, radius / 2);
                var placed = false;
                for (int j = 0; j < count; j++)
                {
                    var angle = j * MathF.Tau / count;
                    center = p + radius * new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                    if (Reserve(center, w + 1, 11)) { placed = true; break; }
                }
                if (placed || radius > 700) break;
            }
            var color = start == 0 || i == pins.Count - 1 ? Ink : Red;
            for (int k = start; k <= i; k++)
            {
                var at = Project(pins[k].Point);
                Line(at, center, color, 1);
                svg.Append($"<circle cx='{N(at.X)}' cy='{N(at.Y)}' r='2.5' fill='{color}'/>");
            }
            labels.Add((center, text, w, color));
        }
        foreach (var (p, text, w, color) in labels)
        {
            svg.Append($"<rect x='{N(p.X-w)}' y='{N(p.Y-10)}' width='{N(2*w)}' height='20' rx='10' stroke='white' stroke-width='1.6' fill='{color}'/>");
            Label(p, text, "#FFFFFF", 10, 2 * w - 1);
        }
    }
}
