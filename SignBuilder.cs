using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

// Turns a SignDesign into the two meshes (backing plate and raised details) by running OpenSCAD.
class SignBuilder
{
    const string ScadFileName = "Sign_Maker_Multicolor.scad";

    // Everything after this comment in the .scad file is ignored; the app adds its own geometry instead.
    static readonly Regex ExportMarker = new(
        @"//[ \t]*multi[\s_-]*part[\s_-]+sign[\s_-]+export",
        RegexOptions.IgnoreCase
    );

    // The last branch of icon_2d() in the .scad file. Custom SVG icons are added just before it.
    const string UnknownIconBranch = "else echo(str(\"ERROR: unknown item";

    const string PlateGeometry =
        "if (len(sign_rows) > 0) rounded_plate(sign_width, sign_height, plate_thickness, plate_corner_radius);";

    const string DetailGeometry =
        @"
if (len(sign_rows) > 0)
  translate([0, 0, plate_thickness]) union()
    for (row_index = [0 : len(sign_rows) - 1])
      for (item_index = [0 : len(sign_rows[row_index]) - 1]) {
        item = sign_rows[row_index][item_index];
        icon_h = row_icon_height(sign_rows[row_index]);
        translate([row_left_x(row_index) + item_x_offset(sign_rows[row_index], item_index),
                   row_bottom_y(row_index) + (row_height(sign_rows[row_index]) - item_height(item, icon_h)) / 2, 0])
          draw_item(item, icon_h);
      }";

    // The measured outline of each icon, kept so every icon is only measured once.
    readonly Dictionary<string, Bounds3D> iconBounds = new();

    string ScadFile => Path.Combine(OpenScadRunner.ScadFolder, ScadFileName);

    // Runs OpenSCAD for the plate and the raised details and returns both meshes (null when empty).
    public async Task<Mesh[]> BuildAsync(SignDesign design, CancellationToken cancellationToken)
    {
        if (OpenScadRunner.ExecutablePath == null)
        {
            throw new Exception(
                "OpenSCAD not found. Install it or set the OPENSCAD_PATH environment variable."
            );
        }
        if (!File.Exists(ScadFile))
        {
            throw new Exception("Missing " + ScadFile);
        }

        var svgPaths = design
            .Rows.SelectMany(row => row)
            .Where(item => item.Kind == ItemKind.Svg)
            .Select(item => item.Text)
            .Distinct()
            .ToList();
        string sharedScad = ReadSharedScad(svgPaths);
        var defines = BuildDefines(design);

        var iconNames = SignIcons.All.Select(icon => icon.ScadName).Concat(svgPaths.Select(SvgIconName));
        var unmeasuredIcons = iconNames.Where(name => !iconBounds.ContainsKey(name)).ToList();
        if (unmeasuredIcons.Count > 0)
        {
            foreach (var measured in await MeasureIconsAsync(sharedScad, unmeasuredIcons))
            {
                iconBounds[measured.Key] = measured.Value;
            }
        }
        AddDefine(defines, "icon_bbox", ToJson(iconBounds.Select(ToIconBoundsEntry)));

        string tempFolder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var plate = RenderPartAsync(sharedScad, PlateGeometry, "plate", defines, tempFolder, cancellationToken);
            var details = RenderPartAsync(sharedScad, DetailGeometry, "details", defines, tempFolder, cancellationToken);
            return await Task.WhenAll(plate, details);
        }
        finally
        {
            Directory.Delete(tempFolder, true);
        }
    }

    // The .scad file up to the export marker, with the custom SVG icons added to icon_2d().
    string ReadSharedScad(List<string> svgPaths)
    {
        string source = File.ReadAllText(ScadFile);
        var marker = ExportMarker.Match(source);
        if (!marker.Success)
        {
            throw new Exception("Export marker not found in SCAD file.");
        }
        string sharedScad = source[..marker.Index];

        string svgBranches = string.Concat(
            svgPaths.Select(path =>
                $"else if (name == \"{SvgIconName(path)}\") import({ToJson(CleanSvg(path))}); "
            )
        );
        return sharedScad.Replace(UnknownIconBranch, svgBranches + UnknownIconBranch);
    }

    // Renders one part (plate or details) to a mesh, or null when the part is empty.
    static async Task<Mesh> RenderPartAsync(
        string sharedScad,
        string geometry,
        string partName,
        List<string> defines,
        string tempFolder,
        CancellationToken cancellationToken
    )
    {
        string scadPath = Path.Combine(tempFolder, partName + ".scad");
        string stlPath = Path.Combine(tempFolder, partName + ".stl");
        File.WriteAllText(scadPath, sharedScad + "\n" + geometry + "\n");

        var arguments = new[] { "-o", stlPath }.Concat(defines).Append(scadPath);
        var (exitCode, output) = await OpenScadRunner.RunAsync(arguments, cancellationToken);
        if (File.Exists(stlPath))
        {
            return StlReader.Read(stlPath);
        }
        if (exitCode != 0 && !output.Contains("empty", StringComparison.OrdinalIgnoreCase))
        {
            throw new Exception("OpenSCAD failed: " + output.Trim().Split('\n').Last());
        }
        return null;
    }

    // Measures the outline of each named icon so the .scad file can scale it.
    static async Task<Dictionary<string, Bounds3D>> MeasureIconsAsync(string sharedScad, List<string> iconNames)
    {
        var measured = new Dictionary<string, Bounds3D>();
        string tempFolder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            await Task.WhenAll(
                iconNames.Select(async iconName =>
                {
                    string scadPath = Path.Combine(tempFolder, iconName + ".scad");
                    string stlPath = Path.Combine(tempFolder, iconName + ".stl");
                    File.WriteAllText(scadPath, sharedScad + $"\nlinear_extrude(1) icon_2d(\"{iconName}\");\n");
                    await OpenScadRunner.RunAsync(new[] { "-o", stlPath, scadPath }, CancellationToken.None);

                    if (!File.Exists(stlPath))
                    {
                        return;
                    }
                    Mesh mesh = StlReader.Read(stlPath);
                    if (mesh == null)
                    {
                        return;
                    }
                    lock (measured)
                    {
                        measured[iconName] = Bounds3D.Of(new[] { mesh }).Value;
                    }
                })
            );
            return measured;
        }
        finally
        {
            Directory.Delete(tempFolder, true);
        }
    }

    // One entry of the icon_bbox list: [name, xmin, ymin, xmax, ymax].
    static object[] ToIconBoundsEntry(KeyValuePair<string, Bounds3D> icon) =>
        new object[] { icon.Key, icon.Value.MinX, icon.Value.MinY, icon.Value.MaxX, icon.Value.MaxY };

    // Converts the design into OpenSCAD -D arguments, throwing on invalid numbers.
    static List<string> BuildDefines(SignDesign design)
    {
        var defines = new List<string>();
        var (texts, rowDefinitions) = DescribeRows(design.Rows);
        AddDefine(defines, "texts", ToJson(texts));
        AddDefine(defines, "row_definitions", ToJson(rowDefinitions));
        AddDefine(defines, "text_font", ToJson(SignFonts.ToOpenScadFont(design.FontName)));
        AddDefine(defines, "row_align", ToJson(design.RowAlignment));
        AddDefine(defines, "wrap_text", design.WrapText ? "true" : "false");
        AddDefine(defines, "icons_right", design.IconsRight ? "true" : "false");

        foreach (NumberField field in NumberFields.All)
        {
            string text = design.NumberTexts[field.ScadName];
            if (field.IsSizeLimit && NumberFields.IsUnlimited(text))
            {
                continue; // no limit: leave the .scad default (effectively infinite)
            }
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            {
                throw new Exception($"{field.Label}: enter a valid number.");
            }
            if (value < field.MinValue)
            {
                throw new Exception($"{field.Label}: must be at least {field.MinValue}.");
            }
            if (field.ScadName != NumberFields.MaxWidth)
            {
                AddDefine(defines, field.ScadName, value.ToString("G", CultureInfo.InvariantCulture));
            }
        }
        return defines;
    }

    // Describes the rows the way the .scad file expects them: every text in order, and one string per row.
    // A row string lists its items separated by spaces, e.g. "exit text1 arrow_left".
    // text1 is the first text, braille2 is the second text shown as braille only.
    static (List<string> Texts, List<string> RowDefinitions) DescribeRows(List<List<SignItem>> rows)
    {
        var texts = new List<string>();
        var rowDefinitions = new List<string>();
        foreach (var row in rows)
        {
            var itemNames = new List<string>();
            foreach (SignItem item in row)
            {
                if (item.Kind == ItemKind.Icon)
                {
                    itemNames.Add(SignIcons.All[item.Icon].ScadName);
                }
                else if (item.Kind == ItemKind.Svg)
                {
                    itemNames.Add(SvgIconName(item.Text));
                }
                else if (item.Kind == ItemKind.Space)
                {
                    itemNames.Add("space");
                }
                else if (item.Text.Trim() != "")
                {
                    texts.Add(item.Text.Trim());
                    string kind = item.BrailleOnly ? "braille" : "text";
                    itemNames.Add(kind + texts.Count);
                }
            }
            if (itemNames.Count > 0)
            {
                rowDefinitions.Add(string.Join(' ', itemNames));
            }
        }
        return (texts, rowDefinitions);
    }

    static void AddDefine(List<string> defines, string name, string value)
    {
        defines.Add("-D");
        defines.Add($"{name}={value}");
    }

    // Serialises a value as JSON for OpenSCAD.
    static string ToJson(object value) => JsonSerializer.Serialize(value, AppJson.Options);

    // Returns a unique icon name for an SVG path.
    static string SvgIconName(string path) => "svg" + (uint)path.GetHashCode() + "z";

    // Writes a copy of the SVG without light or background shapes (OpenSCAD ignores colour) and returns its path.
    static string CleanSvg(string path)
    {
        string folder = Directory
            .CreateDirectory(Path.Combine(Path.GetTempPath(), "signdesigner_svg"))
            .FullName;
        string cleanedFile = Path.Combine(folder, SvgIconName(path) + ".svg");
        File.WriteAllText(cleanedFile, RemoveLightShapes(File.ReadAllText(path)));
        return cleanedFile.Replace('\\', '/');
    }

    // Shapes filled with none, white, transparent or a light colour are background, so they are removed.
    static string RemoveLightShapes(string svg)
    {
        const string shapeWithFill =
            @"<(rect|path|circle|ellipse|polygon)\b[^>]*\bfill\s*[=:]\s*[""']{0,1}(none|white|transparent|#[0-9a-f]{3,6})\b[^>]*>";
        return Regex.Replace(
            svg,
            shapeWithFill,
            shape => IsDark(shape.Groups[2].Value) ? shape.Value : "",
            RegexOptions.IgnoreCase
        );
    }

    // True for a hex colour (#rgb or #rrggbb) whose average brightness is 128 or less.
    static bool IsDark(string fill)
    {
        string hex = fill.TrimStart('#');
        if (hex.Length == 3)
        {
            hex = string.Concat(hex.Select(digit => "" + digit + digit));
        }
        if (hex.Length != 6)
        {
            return false;
        }
        int red = Convert.ToInt32(hex[..2], 16);
        int green = Convert.ToInt32(hex[2..4], 16);
        int blue = Convert.ToInt32(hex[4..], 16);
        return (red + green + blue) / 3 <= 128;
    }
}
