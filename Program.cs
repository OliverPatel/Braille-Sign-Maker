using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

record Mesh(List<(float X, float Y, float Z)> V, List<int> T);

class App : Application
{
    // Registers the Fluent theme for the app.
    public override void Initialize() => Styles.Add(new FluentTheme());

    // Creates the main window once Avalonia has started.
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
            d.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}

static class Program
{
    // Starts the Avalonia desktop app.
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

class PreviewView : Control
{
    public Mesh[] M;

    // Draws the sign from above, dynamic sizing, by filling every upward-facing triangle.
    public override void Render(DrawingContext c)
    {
        if (M == null)
            return;

        var all = M.Where(m => m != null).SelectMany(m => m.V).ToList();

        if (all.Count == 0)
            return;

        double x0 = all.Min(v => v.X);
        double x1 = all.Max(v => v.X);
        double y0 = all.Min(v => v.Y);
        double y1 = all.Max(v => v.Y);
        double s = Math.Min(
            (Bounds.Width - 40) / (x1 - x0 + 1e-6),
            (Bounds.Height - 40) / (y1 - y0 + 1e-6)
        );
        using (
            c.PushTransform(
                new Matrix(
                    s,
                    0,
                    0,
                    -s,
                    (Bounds.Width - (x1 - x0) * s) / 2 - x0 * s,
                    (Bounds.Height + (y1 - y0) * s) / 2 + y0 * s
                )
            )
        )
            for (int i = 0; i < 2; i++)
            {
                if (M[i] == null)
                    continue;
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                    for (int k = 0; k < M[i].T.Count; k += 3)
                    {
                        var a = M[i].V[M[i].T[k]];
                        var b = M[i].V[M[i].T[k + 1]];
                        var d = M[i].V[M[i].T[k + 2]];

                        if ((b.X - a.X) * (d.Y - a.Y) - (b.Y - a.Y) * (d.X - a.X) <= 0)
                            continue;
                        ctx.BeginFigure(new Point(a.X, a.Y), true);
                        ctx.LineTo(new Point(b.X, b.Y));
                        ctx.LineTo(new Point(d.X, d.Y));
                        ctx.EndFigure(true);
                    }
                IBrush brush = Brushes.WhiteSmoke;
                if (i == 0)
                {
                    brush = new SolidColorBrush(Color.FromRgb(46, 60, 84));
                }
                c.DrawGeometry(brush, null, g);
            }
    }
}

class MainWindow : Window
{
    //matches with .scad file
    static readonly string[] Icons =
    {
        "exit",
        "mens",
        "womens",
        "unisex",
        "wheelchair",
        "arrow_up",
        "arrow_down",
        "arrow_left",
        "arrow_right",
    };

    //names displayed in the app
    static readonly string[] IconLabels =
    {
        "Exit",
        "Men's",
        "Women's",
        "Unisex",
        "Wheelchair",
        "Arrow up",
        "Arrow down",
        "Arrow left",
        "Arrow right",
    };

    // N = variable name in the .scad file (do not change), L = label shown in the app,
    static readonly (string N, string L, string D, double Min)[] Fields =
    {
        ("icon_size", "Icon height", "40", 10),
        ("gap", "Space between items", "8", 0),
        ("row_gap", "Space between rows", "8", 0),
        ("text_size", "Text size", "15", 4),
        ("text_height", "Raised text height", "0.6", 0.2),
        ("line_gap", "Text to braille gap", "8", 0),
        ("base_thick", "Base thickness", "2", 1),
        ("padding", "Border around content", "10", 0),
        ("corner_r", "Corner radius", "4", 0),
        ("dot_d", "Braille dot diameter", "1.4", 0.8),
        ("dot_h", "Braille dot height", "0.6", 0.2),
        ("dot_sp", "Braille dot spacing", "2.4", 1.5),
        ("cell_w", "Braille cell spacing", "6.0", 4),
        ("max_sign_len", "Max sign length", "inf", 10),
        ("max_sign_wid", "Max sign width", "inf", 10),
    };
    const string BaseGeo = "if (len(sign_rows) > 0) rounded_plate(sw, sh, base_thick, corner_r);";
    const string DetailGeo =
        @"
if (len(sign_rows) > 0)
  translate([0, 0, base_thick]) union()
    for (k = [0 : len(sign_rows) - 1])
      for (i = [0 : len(sign_rows[k]) - 1]) {
        it = sign_rows[k][i];
        hs = row_icon_h(sign_rows[k]);
        translate([row_x(k) + item_x(sign_rows[k], i),
                   row_bottom(k) + (row_h(sign_rows[k]) - ih(it, hs)) / 2, 0])
          draw_item(it, hs);
      }";

    class Item
    {
        public string Kind;
        public string Text = "";
        public int Icon;
    }

    record State(List<List<Item>> Rows, int Align, string[] Nums, string Font, string FontStyle);

    static readonly Regex Marker = new(
        @"//[ \t]*multi[\s_-]*part[\s_-]+sign[\s_-]+export",
        RegexOptions.IgnoreCase
    );
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JsonSerializerOptions Json = new()
    {
        IncludeFields = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    static readonly string ScadDir = Path.Combine(AppContext.BaseDirectory, "scad");
    static readonly string ScadFile = Path.Combine(ScadDir, "Sign_Maker_Multicolor.scad");
    static readonly string Exe = FindExe();
    readonly List<List<Item>> data = new()
    {
        new()
        {
            new Item { Kind = "text", Text = "Hello" },
        },
    };
    readonly StackPanel rowsPanel = new() { Spacing = 16 };
    readonly ComboBox align = new()
    {
        ItemsSource = new[] { "left", "center", "right" },
        SelectedIndex = 0,
    };
    const string DefaultFont = "wickliffe sans";
    const string DefaultFontStyle = "Medium";
    readonly ComboBox fontBox = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly TextBox fontStyle = new()
    {
        Text = DefaultFontStyle,
        Watermark = "e.g. Bold, Italic (optional)",
    };
    readonly Dictionary<string, TextBox> nums = new();
    readonly TextBlock status = new()
    {
        Margin = new Thickness(12),
        TextWrapping = TextWrapping.Wrap,
    };
    readonly PreviewView view = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(800) };
    readonly Dictionary<string, float[]> bb = new();
    readonly Stack<string> undo = new(),
        redo = new();
    CancellationTokenSource cts;
    string last;

    // Builds the whole window
    public MainWindow()
    {
        Title = "Sign Designer";
        WindowState = WindowState.Maximized;
        var dark = new ToggleSwitch
        {
            Content = "Dark mode",
            IsChecked = Application.Current.ActualThemeVariant == ThemeVariant.Dark,
        };
        dark.IsCheckedChanged += (_, _) =>
        {
            if (dark.IsChecked == true)
                Application.Current.RequestedThemeVariant = ThemeVariant.Dark;
            else
                Application.Current.RequestedThemeVariant = ThemeVariant.Light;
        };
        var size = new Slider
        {
            Minimum = 10,
            Maximum = 24,
            Value = 14,
        };
        size.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty)
                return;
            FontSize = size.Value;
            Application.Current.Resources["ControlContentThemeFontSize"] = size.Value;
        };
        align.SelectionChanged += (_, _) => Schedule();
        var dims = new StackPanel { Spacing = 8, Margin = new Thickness(0, 6) };
        foreach (var f in Fields)
        {
            var tb = new TextBox { Text = f.D, Width = 100 };
            ToolTip.SetTip(tb, "OpenSCAD variable: " + f.N);
            tb.TextChanged += (_, _) => Schedule();
            nums[f.N] = tb;
            dims.Children.Add(
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = f.L,
                            Width = 110,
                            TextWrapping = TextWrapping.Wrap,
                            VerticalAlignment = VerticalAlignment.Center,
                        },
                        tb,
                    },
                }
            );
        }
        var fonts = new List<string> { DefaultFont };
        try
        {
            fonts.AddRange(
                FontManager
                    .Current.SystemFonts.Select(f => f.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Where(n => !n.Equals(DefaultFont, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            );
        }
        catch { }
        fontBox.ItemsSource = fonts;
        fontBox.SelectedIndex = 0;
        fontBox.SelectionChanged += (_, _) => Schedule();
        fontStyle.TextChanged += (_, _) => Schedule();
        var fontPanel = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0),
            Children =
            {
                new TextBlock { Text = "Font family" },
                fontBox,
                new TextBlock { Text = "Font style" },
                fontStyle,
            },
        };
        var left = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(12),
            Children =
            {
                // new StackPanel
                // {
                //     Orientation = Orientation.Horizontal,
                //     Spacing = 8,
                //     Margin = new Thickness(0, 0, 0, 12),
                //     Children =
                //     {
                //         Btn("\u21B6 Undo", () => Restore(undo, redo)),
                //         Btn("\u21B7 Redo", () => Restore(redo, undo)),
                //     },
                // },
                // new Expander
                // {
                //     Header = "Settings",
                //     Margin = new Thickness(0, 0, 0, 12),
                //     Content = new StackPanel
                //     {
                //         Spacing = 8,
                //         Margin = new Thickness(0, 6),
                //         Children =
                //         {
                //             dark,
                //             new TextBlock { Text = "Font size" },
                //             size,
                //         },
                //     },
                // },

                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Margin = new Thickness(0, 0, 0, 12),
                    Children =
                    {
                        Btn("\u21B6 Undo", () => Restore(undo, redo)),
                        Btn("\u21B7 Redo", () => Restore(redo, undo)),
                        
                        new Expander
                        {
                            Header = "Settings",
                            Content = new StackPanel
                            {
                                Spacing = 8,
                                Margin = new Thickness(8),
                                Children =
                                {
                                    dark,
                                    new TextBlock { Text = "Font size" },
                                    size,
                                },
                            },
                        },
                        
                    },
                },
                Divider(),
                new TextBlock
                {
                    Text = "Rows",
                    FontWeight = FontWeight.Bold,
                    FontSize = 16,
                    Margin = new Thickness(0, 4, 0, 4),
                },
                rowsPanel,
                Btn(
                    "+ Add row",
                    () =>
                    {
                        data.Add(new());
                        Changed();
                    },
                    new Thickness(0, 8, 0, 0)
                ),
                Divider(),
                new TextBlock
                {
                    Text = "Row alignment",
                    FontWeight = FontWeight.Bold,
                    FontSize = 16,
                    Margin = new Thickness(0, 4, 0, 4),
                },
                align,
                Divider(),
                new TextBlock
                {
                    Text = "Text font",
                    FontWeight = FontWeight.Bold,
                    FontSize = 16,
                    Margin = new Thickness(0, 4, 0, 0),
                },
                fontPanel,
                Divider(),
                new Expander { Header = "Dimensions", Content = dims },
                Btn("Export 3MF", Export, new Thickness(0, 24, 0, 8)),
            },
        };
        AddHandler(
            KeyDownEvent,
            (_, e) =>
            {
                if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0)
                    return;
                if (e.Key == Key.Z)
                    Restore(undo, redo);
                else if (e.Key == Key.Y)
                    Restore(redo, undo);
                else
                    return;
                e.Handled = true;
            },
            RoutingStrategies.Tunnel
        ); //380
        var scroll = new ScrollViewer { Width = 480, Content = left };
        DockPanel.SetDock(scroll, Dock.Left);
        DockPanel.SetDock(status, Dock.Bottom);
        var side = new Border
        {
            Child = scroll,
            [!Border.BackgroundProperty] = new DynamicResourceExtension(
                "SystemControlBackgroundChromeMediumLowBrush"
            ),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension(
                "SystemControlForegroundBaseLowBrush"
            ),
            BorderThickness = new Thickness(0, 0, 1, 0),
        };
        DockPanel.SetDock(side, Dock.Left);

        // Main pane: the default window background (preview + status bar).
        var main = new Border
        {
            Child = new DockPanel { Children = { status, view } },
            [!Border.BackgroundProperty] = new DynamicResourceExtension(
                "SystemControlBackgroundAltHighBrush"
            ),
        };

        Content = new DockPanel { Children = { side, main } };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Commit();
            Preview();
        };
        RenderRows();
        last = Snap();
        Schedule();
    }

    // Returns a unique icon name for an SVG path.
    static string SvgName(string path) => "svg" + (uint)path.GetHashCode() + "z";

    // Writes a copy of the SVG without light or background shapes (OpenSCAD ignores colour) and returns its path.
    static string CleanSvg(string path)
    {
        var file = Path.Combine(
            Directory
                .CreateDirectory(Path.Combine(Path.GetTempPath(), "signdesigner_svg"))
                .FullName,
            SvgName(path) + ".svg"
        );
        File.WriteAllText(
            file,
            Regex.Replace(
                File.ReadAllText(path),
                @"<(rect|path|circle|ellipse|polygon)\b[^>]*\bfill\s*[=:]\s*[""']{0,1}(none|white|transparent|#[0-9a-f]{3,6})\b[^>]*>",
                m =>
                {
                    var c = m.Groups[2].Value.TrimStart('#');
                    if (c.Length == 3)
                        c = string.Concat(c.Select(ch => "" + ch + ch));
                    if (
                        c.Length != 6
                        || (
                            Convert.ToInt32(c[..2], 16)
                            + Convert.ToInt32(c[2..4], 16)
                            + Convert.ToInt32(c[4..], 16)
                        ) / 3
                            > 128
                    )
                        return "";
                    return m.Value;
                },
                RegexOptions.IgnoreCase
            )
        );
        return file.Replace('\\', '/');
    }

    // Makes a button that runs an action when clicked.
    static Button Btn(string text, Action click, Thickness? margin = null)
    {
        var b = new Button { Content = text };
        if (margin != null)
            b.Margin = margin.Value;
        b.Click += (_, _) => click();
        return b;
    }

    // Makes a thin horizontal line used to separate sections of the side bar.
    static Border Divider() =>
        new()
        {
            Height = 1,
            Background = Brushes.Gray,
            Opacity = 0.4,
            Margin = new Thickness(0, 12),
        };

    // Makes a delete button docked to the right.
    static Button Del(Action click)
    {
        var b = Btn("\u2715", click);
        DockPanel.SetDock(b, Dock.Right);
        return b;
    }

    // Makes a menu item that runs an action when clicked.
    static MenuItem MI(string header, Action click)
    {
        var m = new MenuItem { Header = header };
        m.Click += (_, _) => click();
        return m;
    }

    // Moves the list entry at index a to index b.
    static void Move<T>(List<T> l, int a, int b)
    {
        var x = l[a];
        l.RemoveAt(a);
        l.Insert(b, x);
    }

    // Makes a drag handle that moves its item to wherever the pointer is released among the host's children.
    static Control Grip(Panel host, int from, Action<int, int> move)
    {
        var g = new TextBlock
        {
            Text = "\u2261",
            FontSize = 18,
            Padding = new Thickness(4, 0),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeAll),
            VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(g, Dock.Left);
        g.PointerPressed += (_, e) => e.Pointer.Capture(g);
        g.PointerReleased += (_, e) =>
        {
            e.Pointer.Capture(null);
            var y = e.GetPosition(host).Y;
            int to = host.Children.Count(c => c.Bounds.Center.Y < y);
            if (to > from)
                to--;
            if (to != from)
                move(from, to);
        };
        return g;
    }

    // Serialises the rows, alignment and dimension values into a JSON snapshot.
    string Snap() =>
        JsonSerializer.Serialize(
            new State(
                data,
                align.SelectedIndex,
                Fields.Select(f => nums[f.N].Text + "").ToArray(),
                fontBox.SelectedItem as string ?? DefaultFont,
                fontStyle.Text + ""
            ),
            Json
        );

    // Saves a new undo step if the state changed since the last snapshot.
    void Commit()
    {
        var s = Snap();
        if (s == last)
            return;
        undo.Push(last);
        redo.Clear();
        last = s;
    }

    // Applies the latest snapshot from one stack and pushes the current state onto the other (undo or redo).
    void Restore(Stack<string> from, Stack<string> to)
    {
        Commit();
        if (from.Count == 0)
            return;
        to.Push(last);
        last = from.Pop();
        var st = JsonSerializer.Deserialize<State>(last, Json);
        data.Clear();
        data.AddRange(st.Rows);
        align.SelectedIndex = st.Align;
        fontBox.SelectedItem = st.Font;
        fontStyle.Text = st.FontStyle;
        for (int i = 0; i < Fields.Length; i++)
            nums[Fields[i].N].Text = st.Nums[i];
        Changed();
    }

    // Redraws the row editor and schedules a preview update.
    void Changed()
    {
        RenderRows();
        Schedule();
    }

    // Restarts the preview delay timer.
    void Schedule()
    {
        timer.Stop();
        timer.Start();
    }

    // Rebuilds the row editor controls from the data.
    void RenderRows()
    {
        rowsPanel.Children.Clear();
        for (int r = 0; r < data.Count; r++)
        {
            var row = data[r];
            int ri = r;
            var itemsPanel = new StackPanel { Spacing = 4 };
            var card = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new DockPanel
                    {
                        Children =
                        {
                            Del(() =>
                            {
                                if (data.Count > 1)
                                {
                                    data.RemoveAt(ri);
                                    Changed();
                                }
                            }),
                            Grip(rowsPanel, ri, (a, b) =>
                            {
                                Move(data, a, b);
                                Changed();
                            }),
                            new TextBlock
                            {
                                Text = $"Row {r + 1}",
                                FontWeight = FontWeight.Bold,
                                VerticalAlignment = VerticalAlignment.Center,
                            },
                        },
                    },
                    itemsPanel,
                },
            };
            for (int n = 0; n < row.Count; n++)
            {
                var it = row[n];
                int ni = n;
                Control editor;
                if (it.Kind == "text")
                {
                    var tb = new TextBox { Text = it.Text, Watermark = "Text" };
                    tb.TextChanged += (_, _) =>
                    {
                        it.Text = tb.Text + "";
                        Schedule();
                    };
                    editor = tb;
                }
                else if (it.Kind == "icon")
                {
                    var cb = new ComboBox
                    {
                        ItemsSource = IconLabels,
                        SelectedIndex = it.Icon,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                    };
                    cb.SelectionChanged += (_, _) =>
                    {
                        it.Icon = cb.SelectedIndex;
                        Schedule();
                    };
                    editor = cb;
                }
                else
                {
                    var label = new TextBlock
                    {
                        Text = "Space",
                        VerticalAlignment = VerticalAlignment.Center,
                    };
                    if (it.Kind == "svg")
                        label.Text = "SVG: " + Path.GetFileName(it.Text);
                    editor = label;
                }
                itemsPanel.Children.Add(
                    new DockPanel
                    {
                        Children =
                        {
                            Grip(itemsPanel, ni, (a, b) =>
                            {
                                Move(row, a, b);
                                Changed();
                            }),
                            Del(() =>
                            {
                                row.Remove(it);
                                Changed();
                            }),
                            editor,
                        },
                    }
                );
            }
            Action<Item> add = item =>
            {
                row.Add(item);
                Changed();
            };
            var icons = new MenuItem { Header = "Icon" };
            for (int i = 0; i < Icons.Length; i++)
            {
                int k = i;
                icons.Items.Add(MI(IconLabels[i], () => add(new Item { Kind = "icon", Icon = k })));
            }
            icons.Items.Add(MI("Custom SVG...", async () =>
                {
                    var f = await StorageProvider.OpenFilePickerAsync(
                        new FilePickerOpenOptions
                        {
                            FileTypeFilter = new[]
                            {
                                new FilePickerFileType("SVG") { Patterns = new[] { "*.svg" } },
                            },
                        }
                    );
                    if (f.Count > 0 && f[0].TryGetLocalPath() is string p)
                        add(new Item { Kind = "svg", Text = p });
                }));
            var menu = new MenuFlyout();
            menu.Items.Add(MI("Text", () => add(new Item { Kind = "text" })));
            menu.Items.Add(icons);
            menu.Items.Add(MI("Space", () => add(new Item { Kind = "space" })));
            card.Children.Add(
                new Button
                {
                    Content = "+ Add item",
                    Flyout = menu,
                    Margin = new Thickness(0, 4, 0, 0),
                }
            );
            rowsPanel.Children.Add(card);
        }
    }

    static bool IsLimit(string name) => name.StartsWith("max_sign_");

    // True when the text means "no limit" (inf, infinity, empty).
    static bool IsInf(string t)
    {
        t = (t + "").Trim().ToLowerInvariant();
        return t == "" || t == "inf" || t == "infinity" || t == "\u221E";
    }

    // Reads a size limit from its box; infinity when blank, "inf" or not a valid number.
    double Limit(string name) =>
        !IsInf(nums[name].Text)
        && double.TryParse(nums[name].Text, NumberStyles.Float, Inv, out var v)
            ? v
            : double.PositiveInfinity;

    // Describes how the sign goes over the max length/width, or returns null when it fits.
    string LimitWarning(Mesh[] m)
    {
        var v = m.Where(x => x != null).SelectMany(x => x.V).ToList();
        if (v.Count == 0)
            return null;
        double w = v.Max(p => p.X) - v.Min(p => p.X);
        double h = v.Max(p => p.Y) - v.Min(p => p.Y);
        double maxLen = Limit("max_sign_len"),
            maxWid = Limit("max_sign_wid");
        var msgs = new List<string>();
        if (w > maxLen + 0.01)
            msgs.Add(
                $"The sign is {w:F1} mm long, over the max length of {maxLen:G} mm (text is already wrapped as far as it can be)."
            );
        if (h > maxWid + 0.01)
            msgs.Add(
                $"The sign is {h:F1} mm wide, over the max width of {maxWid:G} mm (wrapping the text adds rows, which makes it wider)."
            );
        return msgs.Count == 0 ? null : string.Join("\n", msgs);
    }

    // Shows a yes/no dialog and returns true when the person chooses to continue.
    async Task<bool> Confirm(string title, string message, string yesText)
    {
        var ok = false;
        var dlg = new Window
        {
            Title = title,
            Width = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var yes = new Button { Content = yesText };
        var no = new Button { Content = "Cancel" };
        yes.Click += (_, _) =>
        {
            ok = true;
            dlg.Close();
        };
        no.Click += (_, _) => dlg.Close();
        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { no, yes },
                },
            },
        };
        await dlg.ShowDialog(this);
        return ok;
    }

    // Rebuilds the OpenSCAD meshes and redraws the preview, cancelling any build still running.
    async void Preview()
    {
        if (cts != null)
            cts.Cancel();
        cts = new CancellationTokenSource();
        var ct = cts.Token;
        status.Text = "Updating preview...";
        try
        {
            var m = await Build(ct);
            if (ct.IsCancellationRequested)
                return;
            view.M = m;
            view.InvalidateVisual();
            var v = m.Where(x => x != null).SelectMany(x => x.V).ToList();
            if (v.Count == 0)
                status.Text = "Nothing to preview.";
            else
            {
                status.Text =
                    $"{v.Max(p => p.X) - v.Min(p => p.X):F1} x {v.Max(p => p.Y) - v.Min(p => p.Y):F1} x {v.Max(p => p.Z) - v.Min(p => p.Z):F1} mm";
                var warn = LimitWarning(m);
                if (warn != null)
                    status.Text += "\n\u26A0 " + warn;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            if (!ct.IsCancellationRequested)
                status.Text = e.Message;
        }
    }

    // Rebuilds the meshes, warns if the sign is over the max length/width, asks for a file name and saves a 3MF.
    async void Export()
    {
        status.Text = "Building...";
        Mesh[] m;
        try
        {
            m = await Build(CancellationToken.None);
            if (m[0] == null && m[1] == null)
                throw new Exception("Nothing to export.");
        }
        catch (Exception e)
        {
            status.Text = "Export failed: " + e.Message;
            return;
        }
        var warn = LimitWarning(m);
        if (
            warn != null
            && !await Confirm(
                "Sign is over the size limit",
                warn + "\n\nDo you want to export it anyway?",
                "Export anyway"
            )
        )
        {
            status.Text = "Export cancelled.";
            return;
        }
        var file = await StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions
            {
                SuggestedFileName = "MySign.3mf",
                DefaultExtension = "3mf",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("3MF") { Patterns = new[] { "*.3mf" } },
                },
            }
        );
        if (file == null)
        {
            status.Text = "Export cancelled.";
            return;
        }
        try
        {
            Write3mf(m, file.TryGetLocalPath());
            status.Text = "Exported " + file.TryGetLocalPath();
        }
        catch (Exception e)
        {
            status.Text = "Export failed: " + e.Message;
        }
    }

    // Converts the UI state into OpenSCAD -D arguments, throwing on invalid numbers.
    List<string> Defines()
    {
        var d = new List<string>();

        // Adds one -D argument.
        void D(string n, string v)
        {
            d.Add("-D");
            d.Add($"{n}={v}");
        }

        // Serialises a value as JSON for OpenSCAD.
        string J(object o) => JsonSerializer.Serialize(o, Json);
        var en = new List<string>();
        var rowList = new List<string>();
        foreach (var row in data)
        {
            var toks = new List<string>();
            foreach (var it in row)
                if (it.Kind == "icon")
                    toks.Add(Icons[it.Icon]);
                else if (it.Kind == "svg")
                    toks.Add(SvgName(it.Text));
                else if (it.Kind == "space")
                    toks.Add("space");
                else if (it.Text.Trim() != "")
                {
                    en.Add(it.Text.Trim());
                    toks.Add("text" + en.Count);
                }
            if (toks.Count > 0)
                rowList.Add(string.Join(' ', toks));
        }
        D("language_mode", J("english_only"));
        var family = fontBox.SelectedItem as string ?? DefaultFont;
        var style = (fontStyle.Text + "").Trim();
        D("text_font", J(style == "" ? family : $"{family}:style={style}"));
        D("row_align", J((string)align.SelectedItem));
        for (int i = 0; i < 4; i++)
        {
            var name = "english_text";
            if (i > 0)
                name += "_" + (i + 1);
            var text = "";
            if (i < en.Count)
                text = en[i];
            D(name, J(text));
        }
        D("extra_english_texts", J(en.Skip(4).ToArray()));
        D("extra_maori_texts", J(en.Skip(4).Select(_ => "").ToArray()));
        for (int i = 1; i <= 8; i++)
            D($"row_{i}", J(""));
        D("extra_rows", J(rowList.ToArray()));
        foreach (var f in Fields)
        {
            if (IsLimit(f.N) && IsInf(nums[f.N].Text))
                continue; // no limit: leave the .scad default (effectively infinite)
            if (!double.TryParse(nums[f.N].Text, NumberStyles.Float, Inv, out var n))
                throw new Exception($"{f.L}: enter a valid number.");
            if (n < f.Min)
                throw new Exception($"{f.L}: must be at least {f.Min}.");
            D(f.N, n.ToString("G", Inv));
            if (f.N == "text_height")
                D("icon_t", n.ToString("G", Inv));
        }
        return d;
    }

    // Runs OpenSCAD for the plate and the raised details and returns both meshes (null when empty).
    async Task<Mesh[]> Build(CancellationToken ct)
    {
        if (Exe == null)
            throw new Exception(
                "OpenSCAD not found. Install it or set the OPENSCAD_PATH environment variable."
            );
        if (!File.Exists(ScadFile))
            throw new Exception("Missing " + ScadFile);
        var src = File.ReadAllText(ScadFile);
        var m = Marker.Match(src);
        if (!m.Success)
            throw new Exception("Export marker not found in SCAD file.");
        var shared = src[..m.Index];
        var svgs = data.SelectMany(r => r)
            .Where(i => i.Kind == "svg")
            .Select(i => i.Text)
            .Distinct()
            .ToList();
        const string Unknown = "else echo(str(\"ERROR: unknown item";
        shared = shared.Replace(
            Unknown,
            string.Concat(
                svgs.Select(p =>
                    $"else if (name == \"{SvgName(p)}\") import({JsonSerializer.Serialize(CleanSvg(p), Json)}); "
                )
            ) + Unknown
        );
        var defs = Defines();
        var missing = Icons.Concat(svgs.Select(SvgName)).Where(n => !bb.ContainsKey(n)).ToList();
        if (missing.Count > 0)
            foreach (var kv in await Measure(shared, missing))
                bb[kv.Key] = kv.Value;
        defs.Add("-D");
        defs.Add(
            "icon_bbox="
                + JsonSerializer.Serialize(
                    bb.Select(kv =>
                        new object[] { kv.Key, kv.Value[0], kv.Value[1], kv.Value[2], kv.Value[3] }
                    )
                )
        );
        var tmp = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var jobs = new[] { BaseGeo, DetailGeo }.Select(
                async (string geo, int i) =>
                {
                    var scad = Path.Combine(tmp, i + ".scad");
                    var stl = Path.Combine(tmp, i + ".stl");
                    File.WriteAllText(scad, shared + "\n" + geo + "\n");
                    var (code, log) = await Run(new[] { "-o", stl }.Concat(defs).Append(scad), ct);
                    if (File.Exists(stl))
                        return ReadStl(stl);
                    if (code != 0 && !log.Contains("empty", StringComparison.OrdinalIgnoreCase))
                        throw new Exception("OpenSCAD failed: " + log.Trim().Split('\n').Last());
                    return null;
                }
            );
            return await Task.WhenAll(jobs);
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }

    // Measures the outline of each named icon so the SCAD file can scale it.
    async Task<Dictionary<string, float[]>> Measure(string shared, List<string> names)
    {
        var result = new Dictionary<string, float[]>();
        var tmp = Directory.CreateTempSubdirectory().FullName;
        try
        {
            await Task.WhenAll(
                names.Select(async n =>
                {
                    var scad = Path.Combine(tmp, n + ".scad");
                    var stl = Path.Combine(tmp, n + ".stl");
                    File.WriteAllText(scad, shared + $"\nlinear_extrude(1) icon_2d(\"{n}\");\n");
                    await Run(new[] { "-o", stl, scad }, CancellationToken.None);
                    Mesh mesh = null;
                    if (File.Exists(stl))
                        mesh = ReadStl(stl);
                    if (mesh != null)
                        lock (result)
                            result[n] = new[]
                            {
                                mesh.V.Min(v => v.X),
                                mesh.V.Min(v => v.Y),
                                mesh.V.Max(v => v.X),
                                mesh.V.Max(v => v.Y),
                            };
                })
            );
            return result;
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }

    // Runs OpenSCAD with the given arguments and returns its exit code and output.
    static async Task<(int, string)> Run(IEnumerable<string> args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(Exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = ScadDir,
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        psi.Environment["OPENSCADPATH"] = ScadDir;
        var fonts = Path.Combine(ScadDir, "fonts");
        if (Directory.Exists(fonts))
            psi.Environment["OPENSCAD_FONT_PATH"] = fonts;
        using var p = Process.Start(psi);
        var o = p.StandardOutput.ReadToEndAsync();
        var e = p.StandardError.ReadToEndAsync();
        try
        {
            await p.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try
            {
                p.Kill(true);
            }
            catch { }
            throw;
        }
        return (p.ExitCode, await e + await o);
    }

    // Finds the OpenSCAD executable from OPENSCAD_PATH, PATH, Program Files or /Applications.
    static string FindExe()
    {
        var env = Environment.GetEnvironmentVariable("OPENSCAD_PATH");
        if (File.Exists(env))
            return env;
        var dirs = (Environment.GetEnvironmentVariable("PATH") + "")
            .Split(Path.PathSeparator)
            .ToList();
        foreach (
            var pf in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            }
        )
            if (Directory.Exists(pf))
                dirs.AddRange(Directory.GetDirectories(pf, "OpenSCAD*"));
        if (Directory.Exists("/Applications"))
            dirs.AddRange(
                Directory
                    .GetDirectories("/Applications", "OpenSCAD*.app")
                    .Select(a => a + "/Contents/MacOS")
            );
        var names = new[] { "openscad.com", "openscad.exe", "openscad", "OpenSCAD" };
        return dirs.Where(Directory.Exists)
            .SelectMany(d => names.Select(n => Path.Combine(d, n)))
            .FirstOrDefault(File.Exists);
    }

    // Reads a binary or ASCII STL into merged vertices and triangle indices (null when empty).
    static Mesh ReadStl(string path)
    {
        var b = File.ReadAllBytes(path);
        var pts = new List<(float, float, float)>();
        if (b.Length >= 84 && 84L + BitConverter.ToUInt32(b, 80) * 50L == b.Length)
        {
            for (int o = 84; o < b.Length; o += 50)
            for (int k = 0; k < 3; k++)
                pts.Add(
                    (
                        BitConverter.ToSingle(b, o + 12 + k * 12),
                        BitConverter.ToSingle(b, o + 16 + k * 12),
                        BitConverter.ToSingle(b, o + 20 + k * 12)
                    )
                );
        }
        else
            foreach (var l in Encoding.UTF8.GetString(b).Split('\n'))
            {
                var p = l.Split(
                    ' ',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                );
                if (p.Length == 4 && p[0] == "vertex")
                    pts.Add(
                        (float.Parse(p[1], Inv), float.Parse(p[2], Inv), float.Parse(p[3], Inv))
                    );
            }
        if (pts.Count == 0)
            return null;
        var index = new Dictionary<(float, float, float), int>();
        var verts = new List<(float X, float Y, float Z)>();
        var ids = pts.Select(p =>
            {
                if (!index.TryGetValue(p, out var i))
                {
                    i = verts.Count;
                    index[p] = i;
                    verts.Add(p);
                }
                return i;
            })
            .ToList();
        var tris = new List<int>();
        for (int k = 0; k + 2 < ids.Count; k += 3)
            if (ids[k] != ids[k + 1] && ids[k + 1] != ids[k + 2] && ids[k] != ids[k + 2])
                tris.AddRange(ids.GetRange(k, 3));
        if (tris.Count == 0)
            return null;
        return new Mesh(verts, tris);
    }

    // Writes the plate and details meshes to a 3MF file as two separate objects.
    static void Write3mf(Mesh[] meshes, string path)
    {
        // Formats a float for XML.
        static string F(float f) => f.ToString("R", Inv);
        using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create);

        // Adds a text file to the zip archive.
        void W(string name, string text)
        {
            using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            w.Write(text);
        }
        W(
            "[Content_Types].xml",
            "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'>"
                + "<Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/>"
                + "<Default Extension='model' ContentType='application/vnd.ms-package.3dmanufacturing-3dmodel+xml'/></Types>"
        );
        W(
            "_rels/.rels",
            "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>"
                + "<Relationship Target='/3D/3dmodel.model' Id='rel0' Type='http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel'/></Relationships>"
        );
        var names = new[] { "Backing panel", "Raised details" };
        var sb = new StringBuilder(
            "<model unit='millimeter' xml:lang='en-US' xmlns='http://schemas.microsoft.com/3dmanufacturing/core/2015/02'><resources>"
        );
        for (int i = 0; i < 2; i++)
        {
            if (meshes[i] == null)
                continue;
            sb.Append($"<object id='{i + 1}' name='{names[i]}' type='model'><mesh><vertices>");
            foreach (var v in meshes[i].V)
                sb.Append($"<vertex x='{F(v.X)}' y='{F(v.Y)}' z='{F(v.Z)}'/>");
            sb.Append("</vertices><triangles>");
            for (int k = 0; k < meshes[i].T.Count; k += 3)
                sb.Append(
                    $"<triangle v1='{meshes[i].T[k]}' v2='{meshes[i].T[k + 1]}' v3='{meshes[i].T[k + 2]}'/>"
                );
            sb.Append("</triangles></mesh></object>");
        }
        sb.Append("</resources><build>");
        for (int i = 0; i < 2; i++)
            if (meshes[i] != null)
                sb.Append($"<item objectid='{i + 1}'/>");
        sb.Append("</build></model>");
        W("3D/3dmodel.model", sb.ToString());
    }
}
