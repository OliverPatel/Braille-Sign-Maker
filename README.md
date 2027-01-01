# Braille Sign Maker

Braille Sign Maker is a desktop app (shown in the window as **Sign Designer**) for making tactile braille signs with raised text and icons. Type your text, add icons or your own SVGs, check the live 3D preview, then export a two-part `.3mf` file ready for multicolour 3D printing.

The app is built with C#, .NET 8 and [Avalonia](https://avaloniaui.net/) for Windows, Linux and macOS. [OpenSCAD](https://openscad.org/) generates all of the 3D geometry.

<img src="Examples/Office.png" alt="Men's toilet sign for room 1.23, reading Male Toilet and Wharepaku Tāne, with braille under each line of text" />

_An office door sign with Braille indicators and a custom svg. More examples can be found in the *Examples* folder._

## Features

- **Text with braille.** Braille is generated under each line of text, including macron vowels (ā ē ī ō ū). Any text item can be switched to braille only with the eye button.
- **Built-in icons.** Exit, men's, women's, unisex, wheelchair, and up, down, left and right arrows.
- **Custom SVG icons.** Load your own `.svg` through **Add item → Icon → Custom SVG**.
- **Flexible layout.** Build any number of rows from text, icons, SVGs and spaces. Drag items and rows to reorder them, and align rows left, centre or right. Items in the same position line up in columns.
- **Fonts.** Choose an installed font.
- **Live 3D preview.** Drag to orbit, right-drag or Shift-drag to pan, scroll to zoom and double-click to reset. The overall size is shown in mm.
- **Adjustable dimensions.** Text size, spacing, base thickness, corner radius, border, braille dot sizes and more.
- **Save and reopen.** Exported `.3mf` files contain the design, so you can open them in the app and keep editing.
- **Multicolour export.** **Backing panel** and **Raised details** are separate objects, so each can have its own filament.
- **Accessibility.** Screen reader labels, a spoken description of the sign and size warnings, dark mode and adjustable UI text size.

## Requirements

**OpenSCAD 2026.11 or newer** (a release candidate at the time of writing). The app relies on `textmetrics()`, so the 2021.01 release will not work.

The app looks for OpenSCAD in the `OPENSCAD_PATH` environment variable, then your `PATH`, then Program Files (Windows) or `/Applications` (macOS). `OPENSCAD_PATH` should point to the program itself, not its folder.

## Download

- **[Download for Windows (64-bit)](https://github.com/OliverPatel/Braille-Sign-Maker/releases/latest/download/SignDesigner.exe)**

- **[Mac (Apple Silicon: M1 or newer)](https://github.com/OliverPatel/Braille-Sign-Maker/releases/latest/download/BrailleSignMaker-mac-osx-arm64.zip)**

- **[Linux (x86_64 AppImage)](https://github.com/OliverPatel/Braille-Sign-Maker/releases/latest/download/BrailleSignMaker-x86_64.AppImage)**

**On Windows:** the first launch takes a little longer, and Windows may warn you because the app isn't code-signed.

**On a Mac:** unzip the download and drag **Braille Sign Maker** into Applications. The app isn't notarised, so macOS will block it the first time. Open **System Settings → Privacy & Security** and choose **Open Anyway**.

**Linux:** allow the file to run, then open it:

    chmod +x BrailleSignMaker-x86_64.AppImage
    ./BrailleSignMaker-x86_64.AppImage

## Run from source

```sh
git clone https://github.com/OliverPatel/Braille-Sign-Maker.git
cd Braille-Sign-Maker
dotnet run
```

The OpenSCAD files must be in the `scad/` folder.

## Supported characters

Braille is currently generated as **Grade 1 (uncontracted)** braille. These characters are supported:

| Type          | Characters                   |
| ------------- | ---------------------------- |
| Lowercase     | `abcdefghijklmnopqrstuvwxyz` |
| Uppercase     | `ABCDEFGHIJKLMNOPQRSTUVWXYZ` |
| Macron vowels | `āēīōūĀĒĪŌŪ`                 |
| Digits        | `1234567890`                 |
| Punctuation   | `, ; : - ' ( ) _ .`          |

**Any other character appears as a blank braille cell**

### Adding more characters

Braille mappings are in `scad/braille_table.scad`. Add the character to a string such as `PUNCTUATION`, then add its cells at the same position in the matching array (`PUNCTUATION_CELLS`). Dots 1–3 run down the left column and 4–6 down the right.

## Printing tips

- Open the `.3mf` in any slicer that supports multi-object 3MF files (for example OrcaSlicer or Bambu Studio) and assign one filament to _Backing panel_ and another to _Raised details_.

- Print with the sign flat on the bed, raised details facing up.

- Use the smallest possible nozzle for the raised details such as 0.2mm

- PLA works well, ABS doesn't work as well the plastic is too hard/crunchy. Maybe others will work better but we have not tested this.

## Licence

Released under the [Braille Sign Maker Community Licence v1.0](LICENSE.md). The source is available to use, modify and share, but the software and signs made with it may not be sold. Reasonable service fees and material costs are allowed, as described in the licence.

Copyright © 2026 Oliver Patel ([OliverPatel](https://github.com/OliverPatel)) and Jacob Young ([jacobyoung139](https://github.com/jacobyoung139)).
