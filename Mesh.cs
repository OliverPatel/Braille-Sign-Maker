using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

// A triangle mesh: shared vertices plus triangles stored as groups of three vertex indices.
record Mesh(List<(float X, float Y, float Z)> Vertices, List<int> TriangleIndices);

// The smallest box around some geometry.
readonly record struct Bounds3D(float MinX, float MinY, float MinZ, float MaxX, float MaxY, float MaxZ)
{
    public float SizeX => MaxX - MinX;
    public float SizeY => MaxY - MinY;
    public float SizeZ => MaxZ - MinZ;

    // Bounds of every vertex in the given meshes (null entries are skipped); null when there are no vertices.
    public static Bounds3D? Of(IEnumerable<Mesh> meshes)
    {
        var vertices = meshes.Where(mesh => mesh != null).SelectMany(mesh => mesh.Vertices).ToList();
        if (vertices.Count == 0)
        {
            return null;
        }
        return new Bounds3D(
            vertices.Min(v => v.X),
            vertices.Min(v => v.Y),
            vertices.Min(v => v.Z),
            vertices.Max(v => v.X),
            vertices.Max(v => v.Y),
            vertices.Max(v => v.Z)
        );
    }
}

// Reads the STL files OpenSCAD writes.
static class StlReader
{
    // Reads a binary or ASCII STL into merged vertices and triangle indices (null when empty).
    public static Mesh Read(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        List<(float X, float Y, float Z)> corners;
        if (IsBinaryStl(bytes))
        {
            corners = ReadBinaryCorners(bytes);
        }
        else
        {
            corners = ReadAsciiCorners(bytes);
        }
        if (corners.Count == 0)
        {
            return null;
        }
        return MergeCorners(corners);
    }

    // A binary STL is an 80 byte header, a triangle count, then exactly 50 bytes per triangle.
    static bool IsBinaryStl(byte[] bytes)
    {
        if (bytes.Length < 84)
        {
            return false;
        }
        long expectedLength = 84L + BitConverter.ToUInt32(bytes, 80) * 50L;
        return expectedLength == bytes.Length;
    }

    // Every triangle is 12 bytes of normal, three 12-byte corners and 2 spare bytes.
    static List<(float X, float Y, float Z)> ReadBinaryCorners(byte[] bytes)
    {
        var corners = new List<(float X, float Y, float Z)>();
        for (int triangleStart = 84; triangleStart < bytes.Length; triangleStart += 50)
        {
            for (int corner = 0; corner < 3; corner++)
            {
                int cornerStart = triangleStart + 12 + corner * 12;
                corners.Add(
                    (
                        BitConverter.ToSingle(bytes, cornerStart),
                        BitConverter.ToSingle(bytes, cornerStart + 4),
                        BitConverter.ToSingle(bytes, cornerStart + 8)
                    )
                );
            }
        }
        return corners;
    }

    // In an ASCII STL every corner is a line like "vertex 1.5 2 0".
    static List<(float X, float Y, float Z)> ReadAsciiCorners(byte[] bytes)
    {
        var corners = new List<(float X, float Y, float Z)>();
        foreach (string line in Encoding.UTF8.GetString(bytes).Split('\n'))
        {
            string[] parts = line.Split(
                ' ',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            );
            if (parts.Length == 4 && parts[0] == "vertex")
            {
                corners.Add(
                    (
                        float.Parse(parts[1], CultureInfo.InvariantCulture),
                        float.Parse(parts[2], CultureInfo.InvariantCulture),
                        float.Parse(parts[3], CultureInfo.InvariantCulture)
                    )
                );
            }
        }
        return corners;
    }

    // Shares identical corners between triangles and drops triangles that collapsed to a line or point.
    static Mesh MergeCorners(List<(float X, float Y, float Z)> corners)
    {
        var indexOfVertex = new Dictionary<(float X, float Y, float Z), int>();
        var vertices = new List<(float X, float Y, float Z)>();
        var cornerIndices = new List<int>();
        foreach (var corner in corners)
        {
            if (!indexOfVertex.TryGetValue(corner, out int vertexIndex))
            {
                vertexIndex = vertices.Count;
                indexOfVertex[corner] = vertexIndex;
                vertices.Add(corner);
            }
            cornerIndices.Add(vertexIndex);
        }

        var triangleIndices = new List<int>();
        for (int i = 0; i + 2 < cornerIndices.Count; i += 3)
        {
            int first = cornerIndices[i],
                second = cornerIndices[i + 1],
                third = cornerIndices[i + 2];
            if (first != second && second != third && first != third)
            {
                triangleIndices.Add(first);
                triangleIndices.Add(second);
                triangleIndices.Add(third);
            }
        }
        if (triangleIndices.Count == 0)
        {
            return null;
        }
        return new Mesh(vertices, triangleIndices);
    }
}

// Writes the sign as a 3MF file (a zip of XML files) that slicers can open, and reads the design back out of it.
// 3mf is being gused so the sign can have 2 seperate objects, making it easier for multicolor printing. 
static class ThreeMfFile
{
    static readonly string[] PartNames = { "Backing panel", "Raised details" };

    // The design is stored as one extra file in the zip. Slicers ignore files they do not know about.
    const string DesignEntryName = "Metadata/SignDesigner.json";

    // Writes the plate and details meshes as two separate objects (a null mesh is left out),
    // plus the design so the sign can be opened and edited again.
    public static void Write(Mesh[] meshes, SignDesign design, string path)
    {
        using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        WriteTextEntry(
            zip,
            "[Content_Types].xml",
            "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'>"
                + "<Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/>"
                + "<Default Extension='model' ContentType='application/vnd.ms-package.3dmanufacturing-3dmodel+xml'/>"
                + "<Default Extension='json' ContentType='application/json'/></Types>"
        );
        WriteTextEntry(
            zip,
            "_rels/.rels",
            "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>"
                + "<Relationship Target='/3D/3dmodel.model' Id='rel0' Type='http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel'/></Relationships>"
        );
        WriteTextEntry(zip, "3D/3dmodel.model", BuildModelXml(meshes));
        WriteTextEntry(
            zip,
            DesignEntryName,
            JsonSerializer.Serialize(new SavedSign(SavedSign.CurrentVersion, design), AppJson.Options)
        );
    }

    // Reads the design back out of a 3MF made by this app. Throws a readable message when it cannot.
    public static SignDesign ReadDesign(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var entry = zip.GetEntry(DesignEntryName);
        if (entry == null)
        {
            throw new Exception("This 3MF has no saved design inside. Only 3MF files exported from Sign Designer can be reopened.");
        }
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        var saved = JsonSerializer.Deserialize<SavedSign>(reader.ReadToEnd(), AppJson.Options);
        if (saved == null || saved.Design == null)
        {
            throw new Exception("The saved design in this 3MF is damaged.");
        }
        if (saved.Version > SavedSign.CurrentVersion)
        {
            throw new Exception("This 3MF was saved by a newer version of Sign Designer. Please update the app.");
        }
        return saved.Design;
    }

    static void WriteTextEntry(ZipArchive zip, string entryName, string text)
    {
        using var writer = new StreamWriter(zip.CreateEntry(entryName).Open(), new UTF8Encoding(false));
        writer.Write(text);
    }

    static string BuildModelXml(Mesh[] meshes)
    {
        var xml = new StringBuilder(
            "<model unit='millimeter' xml:lang='en-US' xmlns='http://schemas.microsoft.com/3dmanufacturing/core/2015/02'><resources>"
        );
        for (int i = 0; i < meshes.Length; i++)
        {
            if (meshes[i] != null)
            {
                AppendObject(xml, objectId: i + 1, PartNames[i], meshes[i]);
            }
        }
        xml.Append("</resources><build>");
        for (int i = 0; i < meshes.Length; i++)
        {
            if (meshes[i] != null)
            {
                xml.Append($"<item objectid='{i + 1}'/>");
            }
        }
        xml.Append("</build></model>");
        return xml.ToString();
    }

    static void AppendObject(StringBuilder xml, int objectId, string name, Mesh mesh)
    {
        xml.Append($"<object id='{objectId}' name='{name}' type='model'><mesh><vertices>");
        foreach (var vertex in mesh.Vertices)
        {
            xml.Append($"<vertex x='{Format(vertex.X)}' y='{Format(vertex.Y)}' z='{Format(vertex.Z)}'/>");
        }
        xml.Append("</vertices><triangles>");
        for (int i = 0; i < mesh.TriangleIndices.Count; i += 3)
        {
            xml.Append(
                $"<triangle v1='{mesh.TriangleIndices[i]}' v2='{mesh.TriangleIndices[i + 1]}' v3='{mesh.TriangleIndices[i + 2]}'/>"
            );
        }
        xml.Append("</triangles></mesh></object>");
    }

    static string Format(float value) => value.ToString("R", CultureInfo.InvariantCulture);
}
