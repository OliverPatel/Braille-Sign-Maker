using System.Text.Encodings.Web;
using System.Text.Json;

// This file contains the data structures that describe a sign, and the serialization code for saving and loading them.

// What kind of thing sits in a row of the sign.
enum ItemKind
{
    Text,
    Icon,
    Svg,
    Space,
}

// One item in a row: some text, a built-in icon, a custom SVG or a gap.
class SignItem
{
    public ItemKind Kind;
    public string Text = ""; // the words of a text item, or the file path of an SVG item
    public int Icon; // index into SignIcons.All
    public bool BrailleOnly; // text items show only the braille
    public string SvgContent; // SVG items: the SVG file's text, kept so a saved sign still opens if the file moves

    public SignItem Clone() => (SignItem)MemberwiseClone();
}

// A built-in icon. ScadName must match an icon name in icon_2d() in Sign_Maker_Multicolor.scad.
record SignIcon(string ScadName, string Label);

static class SignIcons
{
    public static readonly SignIcon[] All =
    {
        new("exit", "Exit"),
        new("mens", "Men's"),
        new("womens", "Women's"),
        new("unisex", "Unisex"),
        new("wheelchair", "Wheelchair"),
        new("arrow_up", "Arrow up"),
        new("arrow_down", "Arrow down"),
        new("arrow_left", "Arrow left"),
        new("arrow_right", "Arrow right"),
    };

    public static readonly string[] Labels = All.Select(icon => icon.Label).ToArray();
}

// A number box in the Dimensions panel. ScadName is the OpenSCAD variable it sets (must match the .scad file).
record NumberField(
    string ScadName,
    string Label,
    string DefaultText,
    double MinValue,
    bool IsSizeLimit = false
);

static class NumberFields
{
    public const string MaxLength = "max_sign_len";
    public const string MaxWidth = "max_sign_wid"; // only used for the size warning, OpenSCAD never sees it

    public static readonly NumberField[] All =
    {
        new("default_icon_size", "Icon height", "40", 10),
        new("item_gap", "Space between items", "8", 0),
        new("row_gap", "Space between rows", "8", 0),
        new("text_size", "Text size", "15", 4),
        new("text_raise_height", "Raised text height", "0.6", 0.2),
        new("text_braille_gap", "Text to braille gap", "8", 0),
        new("plate_thickness", "Base thickness", "1", 1),
        new("padding", "Border around content", "10", 0),
        new("plate_corner_radius", "Corner radius", "4", 0),
        new("braille_dot_diameter", "Braille dot diameter", "1.0", 0.8),
        new("braille_dot_height", "Braille dot height", "0.5", 0.2),
        new("braille_dot_spacing", "Braille dot spacing", "2.4", 1.5),
        new("braille_cell_spacing", "Braille cell spacing", "6.0", 4),
        new("braille_indicator_diameter", "Braille indicator diameter", "6", 2),
        new(MaxLength, "Max sign length", "256", 10, IsSizeLimit: true),
        new(MaxWidth, "Max sign width", "256", 10, IsSizeLimit: true),
    };

    // True when the text means "no limit" (inf, infinity, empty).
    public static bool IsUnlimited(string text)
    {
        string trimmed = (text + "").Trim().ToLowerInvariant();
        return trimmed == "" || trimmed == "inf" || trimmed == "infinity" || trimmed == "\u221E";
    }
}

static class SignFonts
{
    // public const string DefaultName = "wickliffe sans";
    // const string DefaultStyle = "Medium";
    public const string DefaultName = "Liberation Sans";
    const string DefaultStyle = "Bold";


    public static string[] WeightsFor(string fontName) =>
        fontName == DefaultName
            ? new[] { "Regular", "Bold" }
            : new[] { "Light", "Regular", "Medium", "SemiBold", "Bold" };

    public static string DefaultWeightFor(string fontName) =>
        fontName == DefaultName ? DefaultStyle : "Regular";

    public static string ToOpenScadFont(string fontName, string weight) =>
        $"{fontName}:style={weight ?? DefaultWeightFor(fontName)}";
}

// Everything the person has set up in the window. This is what the sign builder works from,
// what undo and redo keep, and what is saved inside an exported 3MF so the sign can be opened again.
record SignDesign(
    List<List<SignItem>> Rows,
    string RowAlignment,
    string FontName,
    bool WrapText,
    bool IconsRight,
    bool BrailleIndicators,
    bool BrailleAtBottom,
    Dictionary<string, string> NumberTexts, // the text typed in each number box, by OpenSCAD variable name
    string FontWeightName = null
);

// What is stored in the 3MF file. The version number is used to upgrade old files to the current format.
record SavedSign(int Version, SignDesign Design)
{
    public const int CurrentVersion = 1;
}

static class AppJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        IncludeFields = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}
