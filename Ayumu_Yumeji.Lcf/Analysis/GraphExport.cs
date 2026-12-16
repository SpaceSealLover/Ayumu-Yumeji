using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace Ayumu_Yumeji.Lcf;

public enum ExportDash : byte { Solid, Dotted, Dashed, Wavy }

public readonly record struct ExportPlace(int Map, int Event, int Page, int Line, int X, int Y, int Through);

public sealed record ExportWay(int Count, WayKind Kind, ExportPlace? First)
{
    public static readonly ExportWay None = new(0, WayKind.Free, null);

    public static ExportWay Of(MapWay way)
    {
        if (!way.Any || way.Teleports.Length == 0) return None;
        var first = way.First;
        return new ExportWay(way.Count, way.Kind, new ExportPlace(first.At.Map, first.At.Event, first.At.Page, first.At.Line, first.X, first.Y, first.Through));
    }

    public string KindName => Count == 0 ? "none" : WayWords.Kind(Kind);

    public static ExportDash DashOf(WayKind kind, bool withSave) => kind == WayKind.Uncertain ? ExportDash.Wavy
        : withSave || kind == WayKind.Conditional ? ExportDash.Dashed
        : kind == WayKind.Chance ? ExportDash.Dotted : ExportDash.Solid;
}

public sealed record ExportMap(int Id, string Name, string Caption, float X, float Y, int Distance, int World, bool NoWayIn, int Colour, bool Faint);

public sealed record ExportLink(int A, int B, ExportWay Forth, ExportWay Back, ExportDash Dash, bool Dim, bool ArrowForth, bool ArrowBack, float Opacity);

public sealed record ExportRoute(int Colour, int[] Maps, ExportDash[] Dashes, bool[] Dims);

public sealed record ExportRing(int Distance, float Radius);

public sealed record ExportGraph(int Center, IReadOnlyList<ExportMap> Maps, IReadOnlyList<ExportLink> Links, IReadOnlyList<ExportRoute> Routes, IReadOnlyList<ExportRing> Rings,
                                 bool DrawLinks = true);

public static class GraphExport
{
    private static string Clean(string text)
    {
        foreach (char c in text)
            if (!XmlConvert.IsXmlChar(c) && !char.IsSurrogate(c)) return Strip(text);
        return text;
    }

    private static string Strip(string text)
    {
        var clean = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) clean.Append(c).Append(text[++i]);
            else if (XmlConvert.IsXmlChar(c)) clean.Append(c);
        }
        return clean.ToString();
    }

    private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Colour(int rgb) => $"#{rgb & 0xFFFFFF:x6}";

    public static byte[] Json(ExportGraph graph)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber("center", graph.Center);
            json.WriteStartArray("maps");
            foreach (var map in graph.Maps)
            {
                json.WriteStartObject();
                json.WriteNumber("number", map.Id);
                json.WriteString("name", Clean(map.Name));
                json.WriteNumber("x", map.X);
                json.WriteNumber("y", map.Y);
                if (map.Distance >= 0) json.WriteNumber("distance", map.Distance);
                else json.WriteNull("distance");
                if (map.World > 0) json.WriteNumber("world", map.World);
                else json.WriteNull("world");
                json.WriteBoolean("noWayIn", map.NoWayIn);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("links");
            foreach (var link in graph.Links)
            {
                json.WriteStartObject();
                json.WriteNumber("from", link.A);
                json.WriteNumber("to", link.B);
                JsonWay(json, "forth", link.Forth);
                JsonWay(json, "back", link.Back);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        return stream.ToArray();
    }

    private static void JsonWay(Utf8JsonWriter json, string name, ExportWay way)
    {
        json.WriteStartObject(name);
        json.WriteString("kind", way.KindName);
        json.WriteNumber("teleports", way.Count);
        if (way.First is { } at)
        {
            json.WriteStartObject("first");
            json.WriteNumber("map", at.Map);
            json.WriteNumber("event", at.Event);
            json.WriteNumber("page", at.Page);
            json.WriteNumber("line", at.Line);
            json.WriteNumber("x", at.X);
            json.WriteNumber("y", at.Y);
            json.WriteNumber("through", at.Through);
            json.WriteEndObject();
        }
        else json.WriteNull("first");
        json.WriteEndObject();
    }

    private static readonly (string Id, string Name, string Type)[] NodeKeys =
    [
        ("name", "name", "string"), ("x", "x", "float"), ("y", "y", "float"), ("distance", "distance", "int"), ("world", "world", "int"), ("nowayin", "noWayIn", "boolean"),
    ];

    private static readonly (string Id, string Name, string Type)[] EdgeKeys =
    [
        ("kind", "kind", "string"), ("teleports", "teleports", "int"), ("firstmap", "firstMap", "int"), ("firstevent", "firstEvent", "int"),
        ("firstpage", "firstPage", "int"), ("firstline", "firstLine", "int"), ("firstx", "firstX", "int"), ("firsty", "firstY", "int"), ("firstthrough", "firstThrough", "int"),
    ];

    public static byte[] GraphMl(ExportGraph graph)
    {
        using var stream = new MemoryStream();
        var settings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false), CloseOutput = false };
        using (var xml = XmlWriter.Create(stream, settings))
        {
            xml.WriteStartDocument();
            xml.WriteStartElement("graphml", "http://graphml.graphdrawing.org/xmlns");
            Key(xml, "center", "center", "graph", "int");
            foreach (var (id, name, type) in NodeKeys) Key(xml, id, name, "node", type);
            foreach (var (id, name, type) in EdgeKeys) Key(xml, id, name, "edge", type);
            xml.WriteStartElement("graph");
            xml.WriteAttributeString("id", "maps");
            xml.WriteAttributeString("edgedefault", "directed");
            Data(xml, "center", graph.Center.ToString(CultureInfo.InvariantCulture));
            foreach (var map in graph.Maps)
            {
                xml.WriteStartElement("node");
                xml.WriteAttributeString("id", $"n{map.Id}");
                Data(xml, "name", Clean(map.Name));
                Data(xml, "x", Number(map.X));
                Data(xml, "y", Number(map.Y));
                if (map.Distance >= 0) Data(xml, "distance", map.Distance.ToString(CultureInfo.InvariantCulture));
                if (map.World > 0) Data(xml, "world", map.World.ToString(CultureInfo.InvariantCulture));
                Data(xml, "nowayin", map.NoWayIn ? "true" : "false");
                xml.WriteEndElement();
            }
            int edges = 0;
            foreach (var link in graph.Links)
            {
                if (link.Forth.Count > 0) Edge(xml, edges++, link.A, link.B, link.Forth);
                if (link.Back.Count > 0) Edge(xml, edges++, link.B, link.A, link.Back);
            }
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndDocument();
        }
        return stream.ToArray();
    }

    private static void Key(XmlWriter xml, string id, string name, string domain, string type)
    {
        xml.WriteStartElement("key");
        xml.WriteAttributeString("id", id);
        xml.WriteAttributeString("for", domain);
        xml.WriteAttributeString("attr.name", name);
        xml.WriteAttributeString("attr.type", type);
        xml.WriteEndElement();
    }

    private static void Data(XmlWriter xml, string key, string value)
    {
        xml.WriteStartElement("data");
        xml.WriteAttributeString("key", key);
        xml.WriteString(value);
        xml.WriteEndElement();
    }

    private static void Edge(XmlWriter xml, int number, int from, int to, ExportWay way)
    {
        xml.WriteStartElement("edge");
        xml.WriteAttributeString("id", $"e{number}");
        xml.WriteAttributeString("source", $"n{from}");
        xml.WriteAttributeString("target", $"n{to}");
        Data(xml, "kind", way.KindName);
        Data(xml, "teleports", way.Count.ToString(CultureInfo.InvariantCulture));
        if (way.First is { } at)
        {
            string[] values = [at.Map.ToString(CultureInfo.InvariantCulture), at.Event.ToString(CultureInfo.InvariantCulture), at.Page.ToString(CultureInfo.InvariantCulture),
                               at.Line.ToString(CultureInfo.InvariantCulture), at.X.ToString(CultureInfo.InvariantCulture), at.Y.ToString(CultureInfo.InvariantCulture),
                               at.Through.ToString(CultureInfo.InvariantCulture)];
            for (int i = 0; i < values.Length; i++) Data(xml, EdgeKeys[2 + i].Id, values[i]);
        }
        xml.WriteEndElement();
    }

    private const float NodeWide = MapArrangement.NodeWidth, NodeTall = MapArrangement.NodeHeight, Frame = 2f, Arrow = 10f, Lane = 5f;
    private const int NameLimit = 22;
    private static readonly char[] Blanks = [' ', (char)0x3000];
    private const string Ground = "#0c0d11", LineColour = "#8c95a6", NameColour = "#d0d5de", EmptyColour = "#1a1c23";

    public static byte[] Svg(ExportGraph graph, IReadOnlyDictionary<int, Picture>? pictures = null)
    {
        var maps = graph.Maps;
        var nodeOf = new Dictionary<int, int>(maps.Count);
        for (int i = 0; i < maps.Count; i++) nodeOf[maps[i].Id] = i;
        var half = new (float X, float Y)[maps.Count];
        for (int i = 0; i < maps.Count; i++)
        {
            if (pictures != null && pictures.TryGetValue(maps[i].Id, out var picture) && picture.Width > 0 && picture.Height > 0)
            {
                float scale = MathF.Min((NodeWide - Frame * 2f) / picture.Width, (NodeTall - Frame * 2f) / picture.Height);
                half[i] = (picture.Width * scale * 0.5f + Frame, picture.Height * scale * 0.5f + Frame);
            }
            else half[i] = (NodeWide * 0.5f, NodeTall * 0.5f);
        }
        var frames = new int[maps.Count];
        foreach (var route in graph.Routes)
            foreach (int id in route.Maps.Distinct())
                if (nodeOf.TryGetValue(id, out int node)) frames[node]++;

        float minX = 0f, minY = 0f, maxX = 0f, maxY = 0f;
        bool any = false;
        void Reach(float x0, float y0, float x1, float y1)
        {
            (minX, minY, maxX, maxY) = any ? (MathF.Min(minX, x0), MathF.Min(minY, y0), MathF.Max(maxX, x1), MathF.Max(maxY, y1)) : (x0, y0, x1, y1);
            any = true;
        }
        for (int i = 0; i < maps.Count; i++)
            Reach(maps[i].X - half[i].X - 3f * frames[i] - 4f, maps[i].Y - half[i].Y - 3f * frames[i] - 4f,
                  maps[i].X + half[i].X + 3f * frames[i] + 4f, maps[i].Y + half[i].Y + 3f * frames[i] + 4f + 30f);
        foreach (var ring in graph.Rings) Reach(-ring.Radius - 4f, -ring.Radius - 16f, ring.Radius + 4f, ring.Radius + 4f);
        if (!any) (minX, minY, maxX, maxY) = (0f, 0f, NodeWide, NodeTall);
        const float margin = 24f;
        (minX, minY, maxX, maxY) = (MathF.Floor(minX - margin), MathF.Floor(minY - margin), MathF.Ceiling(maxX + margin), MathF.Ceiling(maxY + margin));

        (float X, float Y) Leave(int node, float fromX, float fromY, float toX, float toY, float grow)
        {
            float dx = toX - fromX, dy = toY - fromY;
            float reachX = MathF.Abs(dx) > 1e-4f ? (half[node].X + grow) / MathF.Abs(dx) : float.MaxValue;
            float reachY = MathF.Abs(dy) > 1e-4f ? (half[node].Y + grow) / MathF.Abs(dy) : float.MaxValue;
            float t = MathF.Min(1f, MathF.Min(reachX, reachY));
            return (fromX + dx * t, fromY + dy * t);
        }

        using var stream = new MemoryStream();
        var settings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false), CloseOutput = false };
        using (var xml = XmlWriter.Create(stream, settings))
        {
            const string xlink = "http://www.w3.org/1999/xlink";
            xml.WriteStartDocument();
            xml.WriteStartElement("svg", "http://www.w3.org/2000/svg");
            xml.WriteAttributeString("xmlns", "xlink", null, xlink);
            xml.WriteAttributeString("viewBox", $"{Number(minX)} {Number(minY)} {Number(maxX - minX)} {Number(maxY - minY)}");
            xml.WriteAttributeString("width", Number(maxX - minX));
            xml.WriteAttributeString("height", Number(maxY - minY));
            xml.WriteStartElement("rect");
            xml.WriteAttributeString("x", Number(minX));
            xml.WriteAttributeString("y", Number(minY));
            xml.WriteAttributeString("width", Number(maxX - minX));
            xml.WriteAttributeString("height", Number(maxY - minY));
            xml.WriteAttributeString("fill", Ground);
            xml.WriteEndElement();

            if (graph.Rings.Count > 0)
            {
                xml.WriteStartElement("g");
                xml.WriteAttributeString("fill", "none");
                xml.WriteAttributeString("stroke", LineColour);
                xml.WriteAttributeString("stroke-opacity", "0.14");
                foreach (var ring in graph.Rings)
                {
                    xml.WriteStartElement("circle");
                    xml.WriteAttributeString("cx", "0");
                    xml.WriteAttributeString("cy", "0");
                    xml.WriteAttributeString("r", Number(ring.Radius));
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
            }

            void Line(float x0, float y0, float x1, float y1, float width, string colour, float opacity, ExportDash dash, float arrow)
            {
                float length = MathF.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
                if (length < 1f) return;
                float ux = (x1 - x0) / length, uy = (y1 - y0) / length;
                bool head = arrow > 0f && length >= arrow * 1.5f;
                float endX = head ? x1 - ux * arrow : x1, endY = head ? y1 - uy * arrow : y1;
                if (dash == ExportDash.Wavy)
                {
                    float height = 1.5f + width * 0.5f, wave = 8f + width * 2f, step = wave / 8f;
                    float reach = MathF.Sqrt((endX - x0) * (endX - x0) + (endY - y0) * (endY - y0));
                    var points = new StringBuilder();
                    for (float t = 0f; ; t += step)
                    {
                        float at = MathF.Min(t, reach), off = height * MathF.Sin(at / wave * MathF.Tau);
                        points.Append(Number(x0 + ux * at - uy * off)).Append(',').Append(Number(y0 + uy * at + ux * off)).Append(' ');
                        if (at >= reach) break;
                    }
                    xml.WriteStartElement("polyline");
                    xml.WriteAttributeString("points", points.ToString().TrimEnd());
                    xml.WriteAttributeString("fill", "none");
                }
                else
                {
                    xml.WriteStartElement("line");
                    xml.WriteAttributeString("x1", Number(x0));
                    xml.WriteAttributeString("y1", Number(y0));
                    xml.WriteAttributeString("x2", Number(endX + ux * (head ? 0.5f : 0f)));
                    xml.WriteAttributeString("y2", Number(endY + uy * (head ? 0.5f : 0f)));
                }
                xml.WriteAttributeString("stroke", colour);
                xml.WriteAttributeString("stroke-width", Number(width));
                if (opacity < 1f) xml.WriteAttributeString("stroke-opacity", Number(opacity));
                if (dash is ExportDash.Dashed or ExportDash.Dotted) xml.WriteAttributeString("stroke-dasharray", dash == ExportDash.Dotted ? "2 3" : "6 4");
                xml.WriteEndElement();
                if (!head) return;
                float sx = -uy * arrow * 0.45f, sy = ux * arrow * 0.45f;
                xml.WriteStartElement("polygon");
                xml.WriteAttributeString("points", $"{Number(x1)},{Number(y1)} {Number(endX + sx)},{Number(endY + sy)} {Number(endX - sx)},{Number(endY - sy)}");
                xml.WriteAttributeString("fill", colour);
                if (opacity < 1f) xml.WriteAttributeString("fill-opacity", Number(opacity));
                xml.WriteEndElement();
            }

            xml.WriteStartElement("g");
            xml.WriteAttributeString("id", "links");
            foreach (var link in graph.DrawLinks ? graph.Links : Array.Empty<ExportLink>())
            {
                if (!nodeOf.TryGetValue(link.A, out int a) || !nodeOf.TryGetValue(link.B, out int b)) continue;
                var (from, to) = ((maps[a].X, maps[a].Y), (maps[b].X, maps[b].Y));
                var tail = Leave(a, from.X, from.Y, to.X, to.Y, 3f);
                var head = Leave(b, to.X, to.Y, from.X, from.Y, 3f);
                if ((head.X - tail.X) * (to.X - from.X) + (head.Y - tail.Y) * (to.Y - from.Y) <= 0f) continue;
                float opacity = link.Opacity * (link.Dim ? 0.45f : 1f);
                bool oneWay = link.ArrowForth != link.ArrowBack;
                if (link.ArrowForth || !link.ArrowBack) Line(tail.X, tail.Y, head.X, head.Y, 1f, LineColour, opacity, link.Dash, oneWay ? Arrow : 0f);
                else Line(head.X, head.Y, tail.X, tail.Y, 1f, LineColour, opacity, link.Dash, oneWay ? Arrow : 0f);
            }
            xml.WriteEndElement();

            xml.WriteStartElement("g");
            xml.WriteAttributeString("id", "routes");
            var lanes = new Dictionary<(int, int), (int Count, int Taken)>();
            var drawn = new List<((float X, float Y) Tail, (float X, float Y) Head, string Colour, bool Dim, ExportDash Dash)>();
            foreach (var route in graph.Routes)
                for (int step = 0; step + 1 < route.Maps.Length; step++)
                {
                    var key = route.Maps[step] < route.Maps[step + 1] ? (route.Maps[step], route.Maps[step + 1]) : (route.Maps[step + 1], route.Maps[step]);
                    lanes[key] = (lanes.GetValueOrDefault(key).Count + 1, 0);
                }
            foreach (var route in graph.Routes)
            {
                string colour = Colour(route.Colour);
                for (int step = 0; step + 1 < route.Maps.Length; step++)
                {
                    int idA = route.Maps[step], idB = route.Maps[step + 1];
                    if (!nodeOf.TryGetValue(idA, out int a) || !nodeOf.TryGetValue(idB, out int b)) continue;
                    var key = idA < idB ? (idA, idB) : (idB, idA);
                    var (sharing, taken) = lanes[key];
                    lanes[key] = (sharing, taken + 1);
                    float fromX = maps[a].X, fromY = maps[a].Y, toX = maps[b].X, toY = maps[b].Y, sideX = 0f, sideY = 0f;
                    float alongX = idA < idB ? toX - fromX : fromX - toX, alongY = idA < idB ? toY - fromY : fromY - toY;
                    float along = MathF.Sqrt(alongX * alongX + alongY * alongY);
                    if (sharing > 1 && along > 1f)
                    {
                        float offset = (taken - (sharing - 1) * 0.5f) * Lane;
                        (sideX, sideY) = (-alongY / along * offset, alongX / along * offset);
                    }
                    var tail = Leave(a, fromX + sideX, fromY + sideY, toX + sideX, toY + sideY, 3f * frames[a] + 1f);
                    var head = Leave(b, toX + sideX, toY + sideY, fromX + sideX, fromY + sideY, 3f * frames[b] + 1f);
                    if ((head.X - tail.X) * (toX - fromX) + (head.Y - tail.Y) * (toY - fromY) <= 0f) continue;
                    bool dim = step < route.Dims.Length && route.Dims[step];
                    drawn.Add((tail, head, colour, dim, step < route.Dashes.Length ? route.Dashes[step] : ExportDash.Solid));
                }
            }
            foreach (var (tail, head, _, _, _) in drawn) Line(tail.X, tail.Y, head.X, head.Y, 5f, Ground, 1f, ExportDash.Solid, 0f);
            foreach (var (tail, head, colour, dim, dash) in drawn) Line(tail.X, tail.Y, head.X, head.Y, 3f, colour, dim ? 0.45f : 1f, dash, Arrow);
            xml.WriteEndElement();

            xml.WriteStartElement("g");
            xml.WriteAttributeString("id", "maps");
            for (int i = 0; i < maps.Count; i++)
            {
                var map = maps[i];
                xml.WriteStartElement("g");
                if (map.Faint) xml.WriteAttributeString("opacity", "0.3");
                xml.WriteElementString("title", Clean($"{map.Id:0000} {map.Name}".TrimEnd()));
                xml.WriteStartElement("rect");
                xml.WriteAttributeString("x", Number(map.X - half[i].X));
                xml.WriteAttributeString("y", Number(map.Y - half[i].Y));
                xml.WriteAttributeString("width", Number(half[i].X * 2f));
                xml.WriteAttributeString("height", Number(half[i].Y * 2f));
                xml.WriteAttributeString("fill", Colour(map.Colour));
                xml.WriteEndElement();
                if (pictures != null && pictures.TryGetValue(map.Id, out var picture) && picture.Width > 0 && picture.Height > 0)
                {
                    xml.WriteStartElement("image");
                    xml.WriteAttributeString("x", Number(map.X - half[i].X + Frame));
                    xml.WriteAttributeString("y", Number(map.Y - half[i].Y + Frame));
                    xml.WriteAttributeString("width", Number(half[i].X * 2f - Frame * 2f));
                    xml.WriteAttributeString("height", Number(half[i].Y * 2f - Frame * 2f));
                    xml.WriteAttributeString("preserveAspectRatio", "none");
                    xml.WriteAttributeString("xlink", "href", xlink, "data:image/png;base64," + Convert.ToBase64String(PngWriter.Encode(picture.Pixels, picture.Width, picture.Height)));
                    xml.WriteEndElement();
                }
                else
                {
                    xml.WriteStartElement("rect");
                    xml.WriteAttributeString("x", Number(map.X - half[i].X + Frame));
                    xml.WriteAttributeString("y", Number(map.Y - half[i].Y + Frame));
                    xml.WriteAttributeString("width", Number(half[i].X * 2f - Frame * 2f));
                    xml.WriteAttributeString("height", Number(half[i].Y * 2f - Frame * 2f));
                    xml.WriteAttributeString("fill", EmptyColour);
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
            }
            xml.WriteEndElement();

            xml.WriteStartElement("g");
            xml.WriteAttributeString("id", "marks");
            xml.WriteAttributeString("fill", "none");
            xml.WriteAttributeString("stroke-width", "2");
            var marked = new int[maps.Count];
            foreach (var route in graph.Routes)
            {
                string colour = Colour(route.Colour);
                for (int i = 0; i < route.Maps.Length; i++)
                {
                    if (!nodeOf.TryGetValue(route.Maps[i], out int node)) continue;
                    int before = marked[node];
                    if (before > 0 && (i == 0 || i == route.Maps.Length - 1 || route.Maps.AsSpan(0, i).Contains(route.Maps[i]))) continue;
                    marked[node] = before + 1;
                    float grow = 3f + before * 3f;
                    xml.WriteStartElement("rect");
                    xml.WriteAttributeString("x", Number(maps[node].X - half[node].X - grow));
                    xml.WriteAttributeString("y", Number(maps[node].Y - half[node].Y - grow));
                    xml.WriteAttributeString("width", Number(half[node].X * 2f + grow * 2f));
                    xml.WriteAttributeString("height", Number(half[node].Y * 2f + grow * 2f));
                    xml.WriteAttributeString("stroke", colour);
                    xml.WriteEndElement();
                }
            }
            xml.WriteEndElement();

            xml.WriteStartElement("g");
            xml.WriteAttributeString("id", "names");
            xml.WriteAttributeString("font-family", "sans-serif");
            xml.WriteAttributeString("font-size", "11");
            xml.WriteAttributeString("text-anchor", "middle");
            xml.WriteAttributeString("fill", NameColour);
            xml.WriteAttributeString("stroke", Ground);
            xml.WriteAttributeString("stroke-width", "3");
            xml.WriteAttributeString("stroke-linejoin", "round");
            xml.WriteAttributeString("paint-order", "stroke");
            for (int i = 0; i < maps.Count; i++)
            {
                float y = maps[i].Y + half[i].Y + 3f * frames[i] + 12f;
                foreach (string line in Wrap(Clean(maps[i].Caption)))
                {
                    xml.WriteStartElement("text");
                    xml.WriteAttributeString("x", Number(maps[i].X));
                    xml.WriteAttributeString("y", Number(y));
                    xml.WriteString(line);
                    xml.WriteEndElement();
                    y += 12f;
                }
            }
            foreach (var ring in graph.Rings)
            {
                xml.WriteStartElement("text");
                xml.WriteAttributeString("x", "0");
                xml.WriteAttributeString("y", Number(-ring.Radius + 4f));
                xml.WriteString(ring.Distance.ToString(CultureInfo.InvariantCulture));
                xml.WriteEndElement();
            }
            xml.WriteEndElement();

            xml.WriteEndElement();
            xml.WriteEndDocument();
        }
        return stream.ToArray();
    }

    private static List<string> Wrap(string text)
    {
        int total = 0;
        foreach (char c in text) total += GameText.Width(c);
        if (total <= NameLimit) return [text];
        int fits = 0, used = 0;
        while (fits < text.Length && used + GameText.Width(text[fits]) <= NameLimit) used += GameText.Width(text[fits++]);
        if (fits > 1 && char.IsHighSurrogate(text[fits - 1])) fits--;
        int blank = text.LastIndexOfAny(Blanks, fits - 1);
        if (blank >= fits / 2 && blank > 0) fits = blank;
        string first = text[..fits].TrimEnd(Blanks), rest = text[fits..].TrimStart(Blanks);
        used = 0;
        for (int i = 0; i < rest.Length; i++) used += GameText.Width(rest[i]);
        if (used > NameLimit)
        {
            int keep = 0;
            used = 0;
            while (keep < rest.Length && used + GameText.Width(rest[keep]) <= NameLimit - 3) used += GameText.Width(rest[keep++]);
            if (keep > 0 && char.IsHighSurrogate(rest[keep - 1])) keep--;
            rest = rest[..keep].TrimEnd(Blanks) + "...";
        }
        return rest.Length == 0 ? [first] : [first, rest];
    }
}
