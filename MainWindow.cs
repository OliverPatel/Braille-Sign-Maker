using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

class MainWindow : Window
{
    static readonly string[] AlignmentOptions = { "left", "center", "right" };

    // The rows of the sign. A new sign starts with one row that says "Hello".
    readonly List<List<SignItem>> rows = new()
    {
        new()
        {
            new SignItem { Kind = ItemKind.Text, Text = "Hello" },
        },
    };
    readonly SignBuilder signBuilder = new();

    // Controls that the sign depends on
    readonly StackPanel rowsPanel = new() { Spacing = 16 };
    readonly ToggleSwitch wrapText = new() { Content = "Wrap text" };
    readonly ToggleSwitch iconsRight = new() { Content = "Icons on right edge" };
    readonly ToggleSwitch brailleIndicators = new() { Content = "Braille indicators" };
    readonly ToggleSwitch brailleAtBottom = new() { Content = "Lump braille at bottom" };
    readonly ComboBox alignment = new()
    {
        ItemsSource = AlignmentOptions,
        SelectedIndex = 0,
        [AutomationProperties.NameProperty] = "Row alignment",
    };
    readonly List<string> fontNames = ListFontNames();
    readonly ComboBox fontBox = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        [AutomationProperties.NameProperty] = "Font family",
    };
    readonly ComboBox weightBox = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        [AutomationProperties.NameProperty] = "Font weight",
    };
    readonly Dictionary<string, TextBox> numberBoxes = new(); // by OpenSCAD variable name
    readonly TextBox status = CreateReadOnlyMessageBox("Status", new Thickness(12));
    readonly TextBox warningText = CreateReadOnlyMessageBox(
        "Size warning",
        new Thickness(12, 0, 12, 12)
    );
    readonly PreviewView preview = new();

    // The preview sits inside this so you can Tab to it and hear a description of the sign.
    readonly PreviewHost previewHost = new()
    {
        Focusable = true,
        TabIndex = 0,
        BorderThickness = new Thickness(2),
        BorderBrush = Brushes.Transparent,
    };

    // Invisible text used only to make the screen reader speak warnings.
    readonly TextBlock announcer = new()
    {
        Height = 1,
        Opacity = 0,
        [AutomationProperties.LiveSettingProperty] = AutomationLiveSetting.Polite,
    };
    readonly DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(800) };
    CancellationTokenSource buildCancellation;
    string noteForStatusBar; // shown once, under the sign size, after the next preview (for example a missing font)

    // Undo and redo
    readonly Stack<string> undoStack = new(),
        redoStack = new();
    string lastSnapshot;

    // Builds the whole window
    public MainWindow()
    {
        Title = "Sign Designer";
        WindowState = WindowState.Maximized;

        wrapText.IsCheckedChanged += (_, _) => SchedulePreview();
        iconsRight.IsCheckedChanged += (_, _) => SchedulePreview();
        brailleIndicators.IsCheckedChanged += (_, _) => SchedulePreview();
        brailleAtBottom.IsCheckedChanged += (_, _) => SchedulePreview();
        alignment.SelectionChanged += (_, _) => SchedulePreview();
        fontBox.ItemsSource = fontNames;
        fontBox.SelectedIndex = 0;
        void ShowWeights()
        {
            string font = SelectedFontName();
            weightBox.ItemsSource = SignFonts.WeightsFor(font);
            weightBox.SelectedItem = SignFonts.DefaultWeightFor(font);
        }
        ShowWeights();
        fontBox.SelectionChanged += (_, _) =>
        {
            ShowWeights();
            SchedulePreview();
        };
        weightBox.SelectionChanged += (_, _) => SchedulePreview();
        AddUndoRedoShortcuts();
        Content = CreateLayout();
        previewTimer.Tick += (_, _) =>
        {
            previewTimer.Stop();
            SaveUndoStep();
            UpdatePreview();
        };
        RenderRows();
        lastSnapshot = TakeSnapshot();
        SchedulePreview();
    }

    // window layout
    // The side bar on the left and the preview with its status bar on the right.
    Control CreateLayout()
    {
        var scroll = new ScrollViewer { Width = 480, Content = CreateSideBarContent() };
        DockPanel.SetDock(scroll, Dock.Left);
        DockPanel.SetDock(status, Dock.Bottom);
        DockPanel.SetDock(warningText, Dock.Bottom);
        DockPanel.SetDock(announcer, Dock.Bottom);
        previewHost.Child = preview;
        previewHost.GotFocus += (_, _) => previewHost.BorderBrush = Brushes.DodgerBlue; // visible focus outline
        previewHost.LostFocus += (_, _) => previewHost.BorderBrush = Brushes.Transparent;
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

        // Main pane: the default window background.
        var main = new Border
        {
            Child = new DockPanel { Children = { status, warningText, announcer, previewHost } },
            [!Border.BackgroundProperty] = new DynamicResourceExtension(
                "SystemControlBackgroundAltHighBrush"
            ),
        };
        return new DockPanel { Children = { side, main } };
    }

    Control CreateSideBarContent()
    {
        return new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(12),
            Children =
            {
                CreateTopButtons(),
                CreateDivider(),
                CreateSectionHeader("Rows"),
                rowsPanel,
                CreateButton(
                    "+ Add row",
                    () =>
                    {
                        rows.Add(new());
                        RowsChanged();
                    },
                    new Thickness(0, 8, 0, 0),
                    spokenName: "Add row"
                ),
                CreateDivider(),
                CreateSectionHeader("Row alignment"),
                alignment,
                CreateDivider(),
                CreateSectionHeader("Text font", bottomMargin: 0),
                CreateFontPanel(),
                CreateDivider(),
                new Expander
                {
                    Header = "Dimensions",
                    [AutomationProperties.NameProperty] = "Dimensions",
                    Content = CreateDimensionsPanel(),
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Margin = new Thickness(0, 24, 0, 8),
                    Children =
                    {
                        CreateButton("Open 3MF", OpenSign),
                        CreateButton("Export 3MF", ExportSign),
                    },
                },
            },
        };
    }

    // Undo, redo and the settings drop-down.
    Control CreateTopButtons()
    {
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(0, 0, 0, 12),
            Children =
            {
                CreateButton(
                    "\u21B6 Undo",
                    () => RestoreSnapshot(undoStack, redoStack),
                    spokenName: "Undo"
                ),
                CreateButton(
                    "\u21B7 Redo",
                    () => RestoreSnapshot(redoStack, undoStack),
                    spokenName: "Redo"
                ),
                new Expander
                {
                    Header = "Settings",
                    [AutomationProperties.NameProperty] = "Settings",
                    Content = new StackPanel
                    {
                        Spacing = 8,
                        Margin = new Thickness(8),
                        Children =
                        {
                            CreateDarkModeToggle(),
                            wrapText,
                            iconsRight,
                            brailleIndicators,
                            brailleAtBottom,
                            new TextBlock { Text = "Font size" },
                            CreateFontSizeSlider(),
                        },
                    },
                },
            },
        };
    }

    ToggleSwitch CreateDarkModeToggle()
    {
        var dark = new ToggleSwitch
        {
            Content = "Dark mode",
            IsChecked = Application.Current.ActualThemeVariant == ThemeVariant.Dark,
        };
        dark.IsCheckedChanged += (_, _) =>
        {
            if (dark.IsChecked == true)
            {
                Application.Current.RequestedThemeVariant = ThemeVariant.Dark;
            }
            else
            {
                Application.Current.RequestedThemeVariant = ThemeVariant.Light;
            }
        };
        return dark;
    }

    // A slider that changes the size of the text in the whole app.
    Slider CreateFontSizeSlider()
    {
        var size = new Slider
        {
            Minimum = 10,
            Maximum = 24,
            Value = 14,
            Width = 200, // fixed, so it does not resize while the font changes
        };
        AutomationProperties.SetName(size, "Font size");
        // Follow the mouse while the button is held down.
        size.AddHandler(
            InputElement.PointerMovedEvent,
            (object _, PointerEventArgs e) =>
            {
                var point = e.GetCurrentPoint(size);
                if (!point.Properties.IsLeftButtonPressed)
                {
                    return;
                }
                var fraction = Math.Clamp((point.Position.X - 10) / (size.Bounds.Width - 20), 0, 1);
                size.Value = size.Minimum + fraction * (size.Maximum - size.Minimum);
            },
            RoutingStrategies.Tunnel,
            true
        );
        size.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty)
            {
                return;
            }
            FontSize = size.Value;
            Application.Current.Resources["ControlContentThemeFontSize"] = size.Value;
        };
        return size;
    }

    // One labelled number box for every field in NumberFields.
    Control CreateDimensionsPanel()
    {
        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(0, 6) };
        foreach (NumberField field in NumberFields.All)
        {
            var box = new TextBox { Text = field.DefaultText, Width = 100 };
            AutomationProperties.SetName(box, field.Label);
            ToolTip.SetTip(box, "OpenSCAD variable: " + field.ScadName);
            box.TextChanged += (_, _) => SchedulePreview();
            numberBoxes[field.ScadName] = box;
            panel.Children.Add(
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = field.Label,
                            Width = 110,
                            TextWrapping = TextWrapping.Wrap,
                            VerticalAlignment = VerticalAlignment.Center,
                        },
                        box,
                    },
                }
            );
        }
        return panel;
    }

    Control CreateFontPanel()
    {
        return new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0),
            Children =
            {
                new TextBlock { Text = "Font family" },
                fontBox,
                new TextBlock { Text = "Font weight" },
                weightBox,
            },
        };
    }

    // The default font first, then every installed font in alphabetical order.
    static List<string> ListFontNames()
    {
        var fontNames = new List<string> { SignFonts.DefaultName };
        try
        {
            fontNames.AddRange(
                FontManager
                    .Current.SystemFonts.Select(font => font.Name)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Where(name =>
                        !name.Equals(SignFonts.DefaultName, StringComparison.OrdinalIgnoreCase)
                    )
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            );
        }
        catch { }
        return fontNames;
    }

    // Ctrl+Z undoes, Ctrl+Y redoes (Cmd on a Mac).
    void AddUndoRedoShortcuts()
    {
        AddHandler(
            KeyDownEvent,
            (_, e) =>
            {
                if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0)
                {
                    return;
                }
                if (e.Key == Key.Z)
                {
                    RestoreSnapshot(undoStack, redoStack);
                }
                else if (e.Key == Key.Y)
                {
                    RestoreSnapshot(redoStack, undoStack);
                }
                else
                {
                    return;
                }
                e.Handled = true;
            },
            RoutingStrategies.Tunnel
        );
    }

    // small control helpers
    // Makes a button that runs an action when clicked.
    static Button CreateButton(
        string text,
        Action click,
        Thickness? margin = null,
        string spokenName = null
    )
    {
        var button = new Button { Content = text };
        if (margin != null)
        {
            button.Margin = margin.Value;
        }
        if (spokenName != null)
        {
            AutomationProperties.SetName(button, spokenName);
        }
        button.Click += (_, _) => click();
        return button;
    }

    // Makes a delete button docked to the right.
    static Button CreateDeleteButton(Action click, string spokenName)
    {
        var button = CreateButton("\u2715", click, spokenName: spokenName);
        DockPanel.SetDock(button, Dock.Right);
        return button;
    }

    // Makes a menu item that runs an action when clicked.
    static MenuItem CreateMenuItem(string header, Action click)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => click();
        return item;
    }

    // Makes a thin horizontal line used to separate sections of the side bar.
    static Border CreateDivider() =>
        new()
        {
            Height = 1,
            Background = Brushes.Gray,
            Opacity = 0.4,
            Margin = new Thickness(0, 12),
        };

    static TextBlock CreateSectionHeader(string text, double bottomMargin = 4) =>
        new()
        {
            Text = text,
            FontWeight = FontWeight.Bold,
            FontSize = 16,
            Margin = new Thickness(0, 4, 0, bottomMargin),
        };

    // A message you can move to with the keyboard so a screen reader reads it. Read-only, so it can't be edited.
    static TextBox CreateReadOnlyMessageBox(string spokenName, Thickness margin)
    {
        return new TextBox
        {
            Margin = margin,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            [AutomationProperties.NameProperty] = spokenName,
            [AutomationProperties.LiveSettingProperty] = AutomationLiveSetting.Polite,
        };
    }

    // Moves the list entry at index from to index to.
    static void MoveEntry<T>(List<T> list, int from, int to)
    // Moves the list entry at index from to index to.
    //static void MoveEntry<T>(List<T> list, int from, int to)
    {
        var entry = list[from];
        list.RemoveAt(from);
        list.Insert(to, entry);
    }

    // Makes a drag handle that moves its entry to wherever the pointer is released among the host's children.
    static Control CreateDragHandle(Panel host, int fromIndex, Action<int, int> move)
    {
        var handle = new TextBlock
        {
            Text = "\u2261",
            FontSize = 18,
            Padding = new Thickness(4, 0),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeAll),
            VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(handle, Dock.Left);
        handle.PointerPressed += (_, e) => e.Pointer.Capture(handle);
        handle.PointerReleased += (_, e) =>
        {
            e.Pointer.Capture(null);
            var releasedY = e.GetPosition(host).Y;
            int toIndex = host.Children.Count(child => child.Bounds.Center.Y < releasedY);
            if (toIndex > fromIndex)
            {
                toIndex--;
            }
            if (toIndex != fromIndex)
            {
                move(fromIndex, toIndex);
            }
        };
        return handle;
    }

    // row editor
    // Rebuilds the row editor controls from the rows.
    void RenderRows()
    {
        rowsPanel.Children.Clear();
        for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            rowsPanel.Children.Add(CreateRowCard(rowIndex));
        }
    }

    // One row: its header (drag handle, title, delete), its items and the "Add item" button.
    Control CreateRowCard(int rowIndex)
    {
        var row = rows[rowIndex];
        var itemsPanel = new StackPanel { Spacing = 4 };
        for (int itemIndex = 0; itemIndex < row.Count; itemIndex++)
        {
            itemsPanel.Children.Add(CreateItemLine(row, itemIndex, itemsPanel));
        }

        var header = new DockPanel
        {
            Children =
            {
                CreateDeleteButton(
                    () =>
                    {
                        if (rows.Count > 1)
                        {
                            rows.RemoveAt(rowIndex);
                            RowsChanged();
                        }
                    },
                    $"Delete row {rowIndex + 1}"
                ),
                CreateDragHandle(rowsPanel, rowIndex, (from, to) =>
                {
                    MoveEntry(rows, from, to);
                    RowsChanged();
                }),
                new TextBlock
                {
                    Text = $"Row {rowIndex + 1}",
                    FontWeight = FontWeight.Bold,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            },
        };
        return new StackPanel
        {
            Spacing = 4,
            Children = { header, itemsPanel, CreateAddItemButton(row) },
        };
    }

    // One item of a row: drag handle, delete button and the editor for that kind of item.
    Control CreateItemLine(List<SignItem> row, int itemIndex, StackPanel itemsPanel)
    {
        var item = row[itemIndex];
        return new DockPanel
        {
            Children =
            {
                CreateDragHandle(itemsPanel, itemIndex, (from, to) =>
                {
                    MoveEntry(row, from, to);
                    RowsChanged();
                }),
                CreateDeleteButton(
                    () =>
                    {
                        row.Remove(item);
                        RowsChanged();
                    },
                    $"Delete item {itemIndex + 1} in row {rows.IndexOf(row) + 1}"
                ),
                CreateItemEditor(item),
            },
        };
    }

    Control CreateItemEditor(SignItem item)
    {
        if (item.Kind == ItemKind.Text)
        {
            return CreateTextEditor(item);
        }
        if (item.Kind == ItemKind.Icon)
        {
            return CreateIconEditor(item);
        }
        var label = new TextBlock { Text = "Space", VerticalAlignment = VerticalAlignment.Center };
        if (item.Kind == ItemKind.Svg)
        {
            label.Text = "SVG: " + Path.GetFileName(item.Text);
        }
        return label;
    }

    // A text box plus an eye button that switches the item to braille only.
    Control CreateTextEditor(SignItem item)
    {
        var textBox = new TextBox { Text = item.Text };
        AutomationProperties.SetName(textBox, "Item text");
        textBox.TextChanged += (_, _) =>
        {
            item.Text = textBox.Text + "";
            SchedulePreview();
        };
        var brailleOnlyButton = new ToggleButton
        {
            Content = "\U0001F441",
            IsChecked = item.BrailleOnly,
            Margin = new Thickness(4, 0, 0, 0),
            [DockPanel.DockProperty] = Dock.Right,
        };
        AutomationProperties.SetName(brailleOnlyButton, "Braille only");
        ToolTip.SetTip(brailleOnlyButton, "Braille only");
        brailleOnlyButton.IsCheckedChanged += (_, _) =>
        {
            item.BrailleOnly = brailleOnlyButton.IsChecked == true;
            SchedulePreview();
        };
        return new DockPanel { Children = { brailleOnlyButton, textBox } };
    }

    Control CreateIconEditor(SignItem item)
    {
        var iconBox = new ComboBox
        {
            ItemsSource = SignIcons.Labels,
            SelectedIndex = item.Icon,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(iconBox, "Icon");
        iconBox.SelectionChanged += (_, _) =>
        {
            item.Icon = iconBox.SelectedIndex;
            SchedulePreview();
        };
        return iconBox;
    }

    // The "+ Add item" button and its menu: text, any built-in icon, a custom SVG or a space.
    Control CreateAddItemButton(List<SignItem> row)
    {
        void AddItem(SignItem item)
        {
            row.Add(item);
            RowsChanged();
        }

        var iconMenu = new MenuItem { Header = "Icon" };
        for (int iconIndex = 0; iconIndex < SignIcons.All.Length; iconIndex++)
        {
            int chosenIcon = iconIndex;
            iconMenu.Items.Add(
                CreateMenuItem(SignIcons.All[iconIndex].Label, () =>
                    AddItem(new SignItem { Kind = ItemKind.Icon, Icon = chosenIcon })
                )
            );
        }
        iconMenu.Items.Add(CreateMenuItem("Custom SVG...", async () =>
            {
                var files = await StorageProvider.OpenFilePickerAsync(
                    new FilePickerOpenOptions
                    {
                        FileTypeFilter = new[]
                        {
                            new FilePickerFileType("SVG") { Patterns = new[] { "*.svg" } },
                        },
                    }
                );
                if (files.Count > 0 && files[0].TryGetLocalPath() is string svgPath)
                {
                    AddItem(
                        new SignItem
                        {
                            Kind = ItemKind.Svg,
                            Text = svgPath,
                            SvgContent = File.ReadAllText(svgPath),
                        }
                    );
                }
            }));

        var menu = new MenuFlyout();
        menu.Items.Add(
            CreateMenuItem("Text", () => AddItem(new SignItem { Kind = ItemKind.Text }))
        );
        menu.Items.Add(iconMenu);
        menu.Items.Add(
            CreateMenuItem("Space", () => AddItem(new SignItem { Kind = ItemKind.Space }))
        );
        var addItemButton = new Button
        {
            Content = "+ Add item",
            Flyout = menu,
            Margin = new Thickness(0, 4, 0, 0),
        };
        AutomationProperties.SetName(addItemButton, $"Add item to row {rows.IndexOf(row) + 1}");
        return addItemButton;
    }

    // Redraws the row editor and schedules a preview update.
    void RowsChanged()
    {
        RenderRows();
        SchedulePreview();
    }

    // Restarts the preview delay timer.
    void SchedulePreview()
    {
        AutomationProperties.SetName(previewHost, DescribeSign());
        previewTimer.Stop();
        previewTimer.Start();
    }

    // Puts the sign into words for screen readers, row by row.
    string DescribeSign()
    {
        var parts = new List<string> { "Sign preview." };
        for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = rows[rowIndex];
            var items = row.Select((item, i) => $"item {i + 1}, {DescribeItem(item)}");
            parts.Add(
                $"Row {rowIndex + 1}: {(row.Count == 0 ? "empty" : string.Join("; ", items))}."
            );
        }
        return string.Join(" ", parts);
    }

    static string DescribeItem(SignItem item) =>
        item.Kind switch
        {
            ItemKind.Text => (item.BrailleOnly ? "braille only text" : "text")
                + (string.IsNullOrWhiteSpace(item.Text) ? ", blank" : $"  {item.Text}"),
            ItemKind.Icon => item.Icon >= 0 && item.Icon < SignIcons.All.Length
                ? $"{SignIcons.All[item.Icon].Label} icon"
                : "icon",
            ItemKind.Svg => $"custom icon, {Path.GetFileNameWithoutExtension(item.Text)}",
            _ => "space",
        };

    // undo and redo
    // Serialises everything in the window into a JSON snapshot.
    string TakeSnapshot() => JsonSerializer.Serialize(CreateDesign(), AppJson.Options);

    // Saves a new undo step if the state changed since the last snapshot.
    void SaveUndoStep()
    {
        string snapshot = TakeSnapshot();
        if (snapshot == lastSnapshot)
        {
            return;
        }
        undoStack.Push(lastSnapshot);
        redoStack.Clear();
        lastSnapshot = snapshot;
    }

    // Applies the latest snapshot from one stack and pushes the current state onto the other (undo or redo).
    void RestoreSnapshot(Stack<string> from, Stack<string> to)
    {
        SaveUndoStep();
        if (from.Count == 0)
        {
            return;
        }
        to.Push(lastSnapshot);
        lastSnapshot = from.Pop();
        ApplyDesign(JsonSerializer.Deserialize<SignDesign>(lastSnapshot, AppJson.Options));
    }

    // Puts a design into the window. Returns a note for the status bar when something could not be restored.
    string ApplyDesign(SignDesign design)
    {
        rows.Clear();
        rows.AddRange(design.Rows);
        alignment.SelectedIndex = Math.Max(0, Array.IndexOf(AlignmentOptions, design.RowAlignment));
        wrapText.IsChecked = design.WrapText;
        iconsRight.IsChecked = design.IconsRight;
        brailleIndicators.IsChecked = design.BrailleIndicators;
        brailleAtBottom.IsChecked = design.BrailleAtBottom;
        foreach (NumberField field in NumberFields.All)
        {
            if (design.NumberTexts.TryGetValue(field.ScadName, out string text))
            {
                numberBoxes[field.ScadName].Text = text;
            }
        }

        string note = null;
        if (fontNames.Contains(design.FontName))
        {
            fontBox.SelectedItem = design.FontName;
        }
        else
        {
            fontBox.SelectedItem = SignFonts.DefaultName;
            note =
                $"The font \"{design.FontName}\" is not installed, so {SignFonts.DefaultName} is being used.";
        }
        if (design.FontWeightName != null && note == null)
        {
            weightBox.SelectedItem = design.FontWeightName;
        }
        RowsChanged();
        return note;
    }

    // building, previewing and exporting

    string SelectedFontName() => fontBox.SelectedItem as string ?? SignFonts.DefaultName;
    string SelectedWeight() => weightBox.SelectedItem as string;

    // Reads everything the sign depends on from the window. The rows are copied, so later edits do not change it.
    SignDesign CreateDesign() =>
        new(
            rows.Select(row => row.Select(item => item.Clone()).ToList()).ToList(),
            (string)alignment.SelectedItem,
            SelectedFontName(),
            wrapText.IsChecked == true,
            iconsRight.IsChecked == true,
            brailleIndicators.IsChecked == true,
            brailleAtBottom.IsChecked == true,
            NumberFields.All.ToDictionary(
                field => field.ScadName,
                field => numberBoxes[field.ScadName].Text + ""
            ),
            SelectedWeight()
        );

    // Rebuilds the OpenSCAD meshes and redraws the preview, cancelling any build still running.
    async void UpdatePreview()
    {
        buildCancellation?.Cancel();
        buildCancellation = new CancellationTokenSource();
        var cancellationToken = buildCancellation.Token;
        status.Text = "Updating preview...";
        try
        {
            var meshes = await signBuilder.BuildAsync(CreateDesign(), cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            preview.Meshes = meshes;
            ShowSizeInStatus(meshes);
            if (noteForStatusBar != null)
            {
                status.Text += "\n" + noteForStatusBar;
                noteForStatusBar = null;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                status.Text = e.Message;
            }
        }
    }

    void ShowSizeInStatus(Mesh[] meshes)
    {
        var bounds = Bounds3D.Of(meshes);
        if (bounds == null)
        {
            status.Text = "Nothing to preview.";
            warningText.Text = "";
            announcer.Text = "";
            return;
        }
        status.Text =
            $"{bounds.Value.SizeX:F1} x {bounds.Value.SizeY:F1} x {bounds.Value.SizeZ:F1} mm";
        string warning = LimitWarning(meshes);
        if (warning == null)
        {
            warningText.Text = "";
        }
        else
        {
            warningText.Text = "Warning: " + warning;
        }
        announcer.Text = warningText.Text; // spoken only when the wording changes
    }

    // Reads a size limit from its box; infinity when blank, "inf" or not a valid number.
    double ReadLimit(string fieldName)
    {
        string text = numberBoxes[fieldName].Text;
        if (
            !NumberFields.IsUnlimited(text)
            && double.TryParse(
                text,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out double limit
            )
        )
        {
            return limit;
        }
        return double.PositiveInfinity;
    }

    // Describes how the sign goes over the max length/width, or returns null when it fits.
    string LimitWarning(Mesh[] meshes)
    {
        var bounds = Bounds3D.Of(meshes);
        if (bounds == null)
        {
            return null;
        }
        double length = bounds.Value.SizeX;
        double width = bounds.Value.SizeY;
        double maxLength = ReadLimit(NumberFields.MaxLength);
        double maxWidth = ReadLimit(NumberFields.MaxWidth);
        var messages = new List<string>();
        if (length > maxLength + 0.01)
        {
            messages.Add(
                $"The sign is {length:F1} mm long, over the max length of {maxLength:G} mm (try turning text wrap on in the settings tab)."
            );
        }
        if (width > maxWidth + 0.01)
        {
            messages.Add(
                $"The sign is {width:F1} mm wide, over the max width of {maxWidth:G} mm (you may need to make this into 2 signs)."
            );
        }
        if (messages.Count == 0)
        {
            return null;
        }
        return string.Join("\n", messages);
    }

    // Rebuilds the meshes, warns if the sign is over the max length/width, asks for a file name and saves a 3MF.
    async void ExportSign()
    {
        status.Text = "Building...";
        Mesh[] meshes;
        SignDesign design = CreateDesign();
        try
        {
            meshes = await signBuilder.BuildAsync(design, CancellationToken.None);
            if (meshes[0] == null && meshes[1] == null)
            {
                throw new Exception("Nothing to export.");
            }
        }
        catch (Exception e)
        {
            status.Text = "Export failed: " + e.Message;
            return;
        }

        string warning = LimitWarning(meshes);
        if (warning != null)
        {
            bool exportAnyway = await Confirm(
                "Sign is over the size limit",
                warning + "\n\nDo you want to export it anyway?",
                "Export anyway"
            );
            if (!exportAnyway)
            {
                status.Text = "Export cancelled.";
                return;
            }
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
            ThreeMfFile.Write(meshes, design, file.TryGetLocalPath());
            status.Text = "Exported " + file.TryGetLocalPath();
        }
        catch (Exception e)
        {
            status.Text = "Export failed: " + e.Message;
        }
    }

    // Asks for a 3MF made by this app and loads the design saved inside it back into the window.
    async void OpenSign()
    {
        var files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("3MF") { Patterns = new[] { "*.3mf" } },
                },
            }
        );
        if (files.Count == 0)
        {
            return;
        }
        try
        {
            SignDesign design = ThreeMfFile.ReadDesign(files[0].TryGetLocalPath());
            noteForStatusBar = ApplyDesign(design);
            SaveUndoStep();
            status.Text = "Opened " + files[0].Name;
        }
        catch (Exception e)
        {
            status.Text = "Could not open the file: " + e.Message;
        }
    }

    // Shows a yes/no dialog and returns true when the person chooses to continue.
    async Task<bool> Confirm(string title, string message, string yesText)
    {
        var confirmed = false;
        var dialog = new Window
        {
            Title = title,
            Width = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var yesButton = new Button { Content = yesText };
        var cancelButton = new Button { Content = "Cancel" };
        yesButton.Click += (_, _) =>
        {
            confirmed = true;
            dialog.Close();
        };
        cancelButton.Click += (_, _) => dialog.Close();
        dialog.Content = new StackPanel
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
                    Children = { cancelButton, yesButton },
                },
            },
        };
        // Start on Cancel and include the warning in its spoken name, so it is read as the dialog opens.
        AutomationProperties.SetName(cancelButton, $"{title}. {message} Cancel");
        AutomationProperties.SetName(yesButton, yesText);
        cancelButton.IsCancel = true; // Escape closes the dialog
        dialog.Opened += (_, _) => cancelButton.Focus();
        await dialog.ShowDialog(this);
        return confirmed;
    }
}

// A border that screen readers treat as a picture, using its automation name as the description.
class PreviewHost : Border
{
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    class Peer : ControlAutomationPeer
    {
        public Peer(Control owner)
            : base(owner) { }

        protected override AutomationControlType GetAutomationControlTypeCore() =>
            AutomationControlType.Image;

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;
    }
}
