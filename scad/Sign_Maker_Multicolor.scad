include <arrow.scad> 
include <exit_sign.scad> 
include <mens_bathroom.scad>
include <womens_bathroom.scad>
include <unisex_bathroom.scad>  
include <wheelchair_accessible.scad> 



/* [Words] */
// Room number text + braille (leave empty for none)
room_number  = "";
// Which languages the text items show, and which is on top
language_mode = "maori_top"; // [maori_top, english_top, english_only, maori_only]
// TEXT 1 - English (leave empty to drop English)
english_text   = "";
// TEXT 1 - Maori (leave empty to drop Maori)
maori_text     = "";
// TEXT 2 - English
english_text_2 = "";
// TEXT 2 - Maori
maori_text_2   = "";
// TEXT 3 - English
english_text_3 = "";
// TEXT 3 - Maori
maori_text_3   = "";
// TEXT 4 - English
english_text_4 = "";
// TEXT 4 - Maori
maori_text_4   = "";

/* [Layout] */
// Pick a ready-made layout, or "custom" to use the rows below (rows are ignored unless this is custom)
layout_preset = "custom"; // [custom, icon_beside_text, icons_room_over_text, icon_room_over_english, text_over_icons]

// Icons used by the presets above (ignored when the preset is "custom")
preset_icon_1 = "exit"; // [exit, mens, womens, unisex, wheelchair, arrow_up, arrow_down, arrow_left, arrow_right]
preset_icon_2 = "mens"; // [exit, mens, womens, unisex, wheelchair, arrow_up, arrow_down, arrow_left, arrow_right]
preset_icon_3 = "wheelchair"; // [exit, mens, womens, unisex, wheelchair, arrow_up, arrow_down, arrow_left, arrow_right]

// ROWS (only used when the preset is custom): items separated by spaces, drawn left to right. Row 1 is the top. Empty rows are skipped.
// ITEMS: exit  mens  womens  unisex  wheelchair  arrow_up  arrow_down  arrow_left  arrow_right
//        room          = room number + braille
//        text1, text2, text3 ... (any number) = that text's Maori + braille + English + braille (order set by language_mode)
//        maori1, maori2 ..., english1, english2 ... = just that one language + braille
//        text          = same as text1 (likewise maori, english)
//        space         = blank gap the width of default_icon_size
//        braille1, braille2 ... = only the braille of that text
// Icons are scaled so the icon itself is as tall as the text beside it (text + gap + braille).
// Items in the same position in different rows (column 1, column 2 ...) all start at the same x.
//        add +room to an icon to put the room number under it, e.g. exit+room
// EXAMPLE: row 1 "exit mens room", row 2 "text1 arrow_left", row 3 "text2 wheelchair"
row_1 = "exit+room text1";
row_2 = "";
row_3 = "";
row_4 = "";
row_5 = "";
row_6 = "";
row_7 = "";
row_8 = "";

// How rows line up with each other
row_align = "center"; // [left, center, right]
// Pin icons at the end of a row to the right edge of the sign, instead of giving them their own column
icons_right = false;
// Icon height (mm) - only used for rows with no text, and for "space"
default_icon_size = 40; // [10:1:120]
// Space between items in a row (mm)
item_gap = 8; // [0:1:40]
// Space between rows (mm)
row_gap = 8; // [0:1:40]

/* [Text Format] */
// Font used for the raised text
text_font = "wickliffe sans:style=Medium";
// Font size - the sign grows with it
text_size   = 8;   // [4:0.5:40]
// Height the letters stick up (mm)
text_raise_height = 0.6; // [0.2:0.1:3]
// Space between the text and its braille (mm)
text_braille_gap    = 8;   // [0:1:30]

/* [Sign] */
// Plate thickness (mm)
plate_thickness = 2;  // [1:0.5:10]
// Border around the content (mm)
padding    = 10; // [0:1:40]
// Rounded corner radius (mm)
plate_corner_radius   = 10; // [0:1:40]

/* [Braille] */
// Dot diameter (mm)
braille_dot_diameter  = 1.4; // [0.8:0.1:2.5]
// Dot height (mm)
braille_dot_height  = 0.6; // [0.2:0.1:1.5]
// Spacing between dots in a cell (mm)
braille_dot_spacing = 2.4; // [1.5:0.1:4]
// Cell to cell spacing (mm)
braille_cell_spacing = 6.0; // [4:0.1:10]

/* [Hidden] */
// Texts and rows beyond the 4 texts / 8 rows above (filled in by the Sign Designer app)
extra_english_texts = [];
extra_maori_texts   = [];
extra_rows          = [];
// Measured outline of each icon: [name, xmin, ymin, xmax, ymax] in icon units (filled in by the app)
icon_bbox = [];
// Text wrap: when on, text that would push a row past max_sign_len wraps at a space, and its braille underneath wraps the same way (filled in by the app)
wrap_text    = false;
max_sign_len = 1e9;
standalone        = false; // stop each file drawing its own sign
unisex_standalone = false;
$fn = 32;

//===========Options End=================================================

include <text.scad>

// Export controls
export_base = true;
export_details = true;

//string helpers 
function join_strings(strings, index = 0) = [
    if (index >= len(strings)) ""
    else str(strings[index], join_strings(strings, index + 1))
][0];
function substring(source, start, length) = [
    if (length <= 0) ""
    else join_strings([for (index = [start : start + length - 1]) source[index]])
][0];
function is_separator(character) = character == " " || character == ",";
function split_items(source, index = 0, word_start = 0, results = []) = [
    if (index >= len(source)) [if (index > word_start) concat(results, [substring(source, word_start, index - word_start)]) else results][0]
    else if (is_separator(source[index])) split_items(source, index + 1, index + 1, [if (index > word_start) concat(results, [substring(source, word_start, index - word_start)]) else results][0])
    else split_items(source, index + 1, word_start, results)
][0];
function sum_list(values, index = 0) = [
    if (index >= len(values)) 0
    else values[index] + sum_list(values, index + 1)
][0];

//presets - lowkey rubbish
row_strings = [
    if (layout_preset == "icon_beside_text") [str(preset_icon_1, "+room text1"), "", "", ""]
    else if (layout_preset == "icons_room_over_text") [str(preset_icon_1, " ", preset_icon_2, " room"), "text1", "", ""]
    else if (layout_preset == "icon_room_over_english") [str(preset_icon_1, " room"), "english1", "", ""]
    else if (layout_preset == "text_over_icons") ["text1", str(preset_icon_1, " ", preset_icon_2, " ", preset_icon_3), "", ""]
    else concat([row_1, row_2, row_3, row_4, row_5, row_6, row_7, row_8], extra_rows)
][0];

//language blocks (text 1, 2, 3 ...)
language_order = [
    if      (language_mode == "english_top")  ["english", "maori"]
    else if (language_mode == "english_only") ["english"]
    else if (language_mode == "maori_only")   ["maori"]
    else                                      ["maori", "english"]
][0];

english_texts = concat([english_text, english_text_2, english_text_3, english_text_4], extra_english_texts);
maori_texts   = concat([maori_text,   maori_text_2,   maori_text_3,   maori_text_4],   extra_maori_texts);

function get_language_text(language, text_number = 1) = [
    if (language == "english") english_texts[text_number - 1]
    else maori_texts[text_number - 1]
][0];
function language_width(language, text_number = 1, max_width = 1e9) = max(widest_wrapped_line(get_language_text(language, text_number), max_width), widest_braille_line(get_language_text(language, text_number), max_width));

language_block_pitch = text_block_height + text_braille_gap;// distance between language blocks

function languages_in_text(text_number) = [for (language = language_order) if (len(get_language_text(language, text_number)) > 0) language];
function text_item_width(text_number, max_width = 1e9) = [
    if (len(languages_in_text(text_number)) > 0) max([for (language = languages_in_text(text_number)) language_width(language, text_number, max_width)])
    else 0
][0];
function text_item_height(text_number, max_width = 1e9) = [
    if (len(languages_in_text(text_number)) > 0) sum_list([for (language = languages_in_text(text_number)) wrapped_block_height(get_language_text(language, text_number), max_width)]) + (len(languages_in_text(text_number)) - 1) * text_braille_gap
    else 0
][0];

room_block_width = max(estimate_text_width(room_number), len(braille_cells(room_number)) * braille_cell_spacing);

//parse rows into items 
// an item is [name, with_room_under, text_number]
function find_plus_index(token) = let(matches = [for (index = [0 : len(token) - 1]) if (token[index] == "+") index]) [
    if (len(matches) > 0) matches[0]
    else -1
][0];
function is_digit(character) = len(search(character, "0123456789")) > 0;
// index where the trailing digits of nm start (len(nm) if there are none)
function find_trailing_digits_start(name, index) = [
    if (index > 0 && is_digit(name[index - 1])) find_trailing_digits_start(name, index - 1)
    else index
][0];
function string_to_number(digits, index = 0, total = 0) = [
    if (index >= len(digits)) total
    else string_to_number(digits, index + 1, total * 10 + search(digits[index], "0123456789")[0])
][0];

function parse_item(token) =
    let(plus_index = find_plus_index(token),
        name = [if (plus_index >= 0) substring(token, 0, plus_index) else token][0],
        suffix = [if (plus_index >= 0) substring(token, plus_index + 1, len(token) - plus_index - 1) else ""][0],
        name_length = len(name),
        digit_start = [if (name_length > 1) find_trailing_digits_start(name, name_length) else name_length][0],
        has_number = digit_start < name_length && digit_start > 0)
    [[if (has_number) substring(name, 0, digit_start) else name][0],
     suffix == "room" && len(room_number) > 0,
     [if (has_number) string_to_number(substring(name, digit_start, name_length - digit_start)) else 1][0]];

function item_has_content(item) = [
    if (item[0] == "text" || item[0] == "braille") len(languages_in_text(item[2])) > 0
    else if (item[0] == "maori") len(get_language_text("maori", item[2])) > 0
    else if (item[0] == "english") len(get_language_text("english", item[2])) > 0
    else if (item[0] == "room") len(room_number) > 0
    else true
][0];

function parse_row(row_string) = [for (token = split_items(row_string)) let(item = parse_item(token)) if (item_has_content(item)) item];

// Item 4th value = width the item may use (only set when wrap_text is on): max length - borders - the other items in the row
function add_wrap_widths(row_items) = [
    if (!wrap_text) row_items
    else [for (index = [0 : len(row_items) - 1])
        concat(row_items[index], [max(max_sign_len - 2 * padding - item_gap * (len(row_items) - 1)
            - sum_list([for (other_index = [0 : len(row_items) - 1]) if (other_index != index) item_width(row_items[other_index], row_icon_height(row_items))]), 3 * text_size)])]
][0];
function item_max_width(item) = [
    if (is_undef(item[3])) 1e9
    else item[3]
][0];

sign_rows = [for (row_string = row_strings) let(row_items = parse_row(row_string)) if (len(row_items) > 0) add_wrap_widths(row_items)];

//sizes 
function is_single_language(name) = name == "maori" || name == "english";

function is_text_item(item) = item[0] == "text" || item[0] == "braille" || is_single_language(item[0]) || item[0] == "room";
function text_based_item_height(item) = [
    if (item[0] == "text" || item[0] == "braille") text_item_height(item[2])
    else text_block_height
][0];

// Height of the icons in a row: the height of the row's text (text + gap + braille).
// Rows with no text use default_icon_size.
function row_icon_height(row) =
    let(text_heights = [for (item = row) if (is_text_item(item)) text_based_item_height(item)])
    [
        if (len(text_heights) > 0) max(text_heights)
        else default_icon_size
    ][0];

// Outline of an icon [xmin, ymin, xmax, ymax]; the whole 100 x 100 box if it has not been measured
function icon_bounds(name) =
    let(matches = [for (entry = icon_bbox) if (entry[0] == name) entry])
    [
        if (len(matches) > 0 && matches[0][4] > matches[0][2]) [matches[0][1], matches[0][2], matches[0][3], matches[0][4]]
        else [-50, -50, 50, 50]
    ][0];
function icon_width(name, icon_h) = let(bounds = icon_bounds(name)) (bounds[2] - bounds[0]) * icon_h / (bounds[3] - bounds[1]);

// hs = icon height for the row the item is in
function braille_only_width(n, max_width = 1e9) =
    max([for (language = languages_in_text(n)) widest_braille_line(get_language_text(language, n), max_width)]);
function braille_only_height(n, max_width = 1e9) =
    sum_list([for (language = languages_in_text(n)) wrapped_braille_height(get_language_text(language, n), max_width) + text_braille_gap]) - text_braille_gap;

function item_width(item, icon_h) = [
    if (item[0] == "braille") braille_only_width(item[2], item_max_width(item))
    else if (item[0] == "text") text_item_width(item[2], item_max_width(item))
    else if (is_single_language(item[0])) language_width(item[0], item[2], item_max_width(item))
    else if (item[0] == "room") room_block_width
    else if (item[0] == "space") default_icon_size
    else if (item[1]) max(icon_width(item[0], icon_h), room_block_width)
    else icon_width(item[0], icon_h)
][0];

function item_height(item, icon_h) = [
    if (item[0] == "braille") braille_only_height(item[2], item_max_width(item))
    else if (item[0] == "text") text_item_height(item[2], item_max_width(item))
    else if (is_single_language(item[0])) wrapped_block_height(get_language_text(item[0], item[2]), item_max_width(item))
    else if (item[0] == "room") text_block_height
    else if (item[0] == "space") 0
    else if (item[1]) icon_h + item_gap + text_block_height
    else icon_h
][0];

function row_height(row) = let(icon_h = row_icon_height(row)) max([for (item = row) item_height(item, icon_h)]);

// Icons at the end of a row can be pinned to the right edge (icons_right)
function is_icon_item(item) = !is_text_item(item) && item[0] != "space";
// index of the first pinned item in a row (len(row) if none are pinned)
function pin_start(row, index = undef) =
    let(i = is_undef(index) ? len(row) : index)
    icons_right && i > 0 && is_icon_item(row[i - 1]) ? pin_start(row, i - 1) : i;

// Columns: the item in position c of every row starts at the same x,
// after the widest item of the columns before it. Pinned icons are not part of any column.
column_count = [
    if (len(sign_rows) > 0) max([for (row = sign_rows) pin_start(row)])
    else 0
][0];
column_widths = [
    if (column_count > 0) [for (column = [0 : column_count - 1]) max([for (row = sign_rows) if (pin_start(row) > column) item_width(row[column], row_icon_height(row))])]
    else []
][0];

function column_x(index) = [
    if (index == 0) 0
    else sum_list([for (previous = [0 : index - 1]) column_widths[previous]]) + item_gap * index
][0];
// width of the items that are in columns
function body_width(row) = let(n = pin_start(row))
    n == 0 ? 0 : column_x(n - 1) + item_width(row[n - 1], row_icon_height(row));
// width of the pinned items from position "from" to the end of the row
function pinned_width(row, from) =
    from >= len(row) ? 0
    : sum_list([for (i = [from : len(row) - 1]) item_width(row[i], row_icon_height(row))]) + item_gap * (len(row) - 1 - from);
function row_width(row) = let(body = body_width(row), pinned = pinned_width(row, pin_start(row)))
    body + pinned + (body > 0 && pinned > 0 ? item_gap : 0);

content_width = [
    if (len(sign_rows) > 0) max([for (row = sign_rows) row_width(row)])
    else 0
][0];

// where a row's column items start, measured from the left padding
function row_start(row) = let(spare = content_width - row_width(row))
    pin_start(row) == 0 || row_align == "left" ? 0
    : row_align == "right" ? spare
    : spare / 2;
function item_x_offset(row, index) =
    index < pin_start(row) ? column_x(index)
    : content_width - pinned_width(row, index) - row_start(row);
content_height = [
    if (len(sign_rows) > 0) sum_list([for (row = sign_rows) row_height(row)]) + row_gap * (len(sign_rows) - 1)
    else 0
][0];

sign_width = content_width + padding * 2;// sign width
sign_height = content_height + padding * 2;// sign height

//positions 
function row_bottom_y(row_index) =
    sign_height - padding
    - [if (row_index == 0) 0 else sum_list([for (previous = [0 : row_index - 1]) row_height(sign_rows[previous])]) + row_index * row_gap][0]
    - row_height(sign_rows[row_index]);

function row_left_x(row_index) = padding + row_start(sign_rows[row_index]);

//pieces 
// Icons are drawn inside a 100 x 100 box centred on 0,0 (only used to measure them)
module icon_2d(name) {
    if      (name == "arrow_up")    scale(0.75) arrow_up();
    else if (name == "arrow_down")  scale(0.75) rotate(180) arrow_up();
    else if (name == "arrow_left")  scale(0.75) rotate(90)  arrow_up();
    else if (name == "arrow_right") scale(0.75) rotate(-90) arrow_up();
    else if (name == "exit")        scale(0.78) translate([-50,-50]) exit_icon();
    else if (name == "mens")        scale(0.68) translate([0,-50]) man();
    else if (name == "womens")      scale(0.68) translate([0,-50]) woman();
    else if (name == "unisex")      scale(0.68 * 0.95) translate([0,-50]) unisex();
    else if (name == "wheelchair")  scale(0.68) translate([-8,-50]) wheelchair();
    else echo(str("ERROR: unknown item '", name, "'"));
}

// Both languages + braille of text number b, lower-left corner at 0,0, left aligned
module draw_text_block(text_number, max_width = 1e9) {
    languages = languages_in_text(text_number);
    translate([-padding, -padding])
        for (index = [0 : len(languages) - 1])
            draw_language_block(get_language_text(languages[index], text_number),
                padding + sum_list([for (below = [0 : len(languages) - 1]) if (below > index) wrapped_block_height(get_language_text(languages[below], text_number), max_width) + text_braille_gap]), max_width);
}

// One string + its braille, lower-left corner at 0,0
module draw_single_block(content, max_width = 1e9) {
    translate([-padding, -padding])
        draw_language_block(content, padding, max_width);
}

// Draw an icon so its outline is h tall with its lower-left corner at x, y
module draw_icon_at(name, x, y, target_height) {
    bounds = icon_bounds(name);
    scale_factor = target_height / (bounds[3] - bounds[1]);
    translate([x - bounds[0] * scale_factor, y - bounds[1] * scale_factor, 0])
        linear_extrude(icon_height)
            scale(scale_factor) icon_2d(name);
}

// Draw one item with its lower-left corner at 0,0
module draw_braille_only(n, max_width = 1e9) {
    languages = languages_in_text(n);
    for (index = [0 : len(languages) - 1])
        translate([braille_dot_diameter / 2,
                   braille_dot_diameter / 2 + sum_list([for (below = [0 : len(languages) - 1]) if (below > index) wrapped_braille_height(get_language_text(languages[below], n), max_width) + text_braille_gap]), 0])
            draw_wrapped_braille(get_language_text(languages[index], n), max_width);
}

module draw_item(item, icon_h) {
    width = item_width(item, icon_h);
    if      (item[0] == "braille") draw_braille_only(item[2], item_max_width(item));
    else if (item[0] == "text")    draw_text_block(item[2], item_max_width(item));
    else if (is_single_language(item[0]))     draw_single_block(get_language_text(item[0], item[2]), item_max_width(item));
    else if (item[0] == "room")    draw_single_block(room_number);
    else if (item[0] == "space")   { }
    else if (item[1]) {
        draw_icon_at(item[0], (width - icon_width(item[0], icon_h)) / 2, text_block_height + item_gap, icon_h);
        translate([(width - room_block_width) / 2, 0, 0]) draw_single_block(room_number);
    }
    else draw_icon_at(item[0], 0, 0, icon_h);
}

//Multi part sign export
// Keep the backing plate as one object and all raised details as a second object.

// Object 1: backing plate
if (export_base && len(sign_rows) > 0)
    color("blue")
        rounded_plate(sign_width, sign_height, plate_thickness, plate_corner_radius);

// Object 2: raised text, icons and Braille
if (export_details && len(sign_rows) > 0)
    color("white")
        translate([0, 0, plate_thickness])
            union()
                for (row_index = [0 : len(sign_rows) - 1])
                    for (item_index = [0 : len(sign_rows[row_index]) - 1]) {
                        item = sign_rows[row_index][item_index];
                        icon_h = row_icon_height(sign_rows[row_index]);
                        translate([
                            row_left_x(row_index) + item_x_offset(sign_rows[row_index], item_index),
                            row_bottom_y(row_index) + (row_height(sign_rows[row_index]) - item_height(item, icon_h)) / 2,
                            0
                        ])
                            draw_item(item, icon_h);
                    }