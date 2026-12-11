include <arrow.scad>
include <exit_sign.scad>
include <mens_bathroom.scad>
include <womens_bathroom.scad>
include <unisex_bathroom.scad>
include <wheelchair_accessible.scad>

// Values below are defaults; the Sign Designer app overrides them with -D.

/* Text */
english_text   = "";
english_text_2 = "";
english_text_3 = "";
english_text_4 = "";
extra_english_texts = [];   // text 5 onwards

/* Layout */
// One string per row, top row first. Items are separated by spaces:
// icon names, textN (text + braille), brailleN (braille only), space
extra_rows = [];
row_align = "center";       // left, center, right
icons_right = false;        // pin icons at the end of a row to the right edge
default_icon_size = 40;     // icon height for rows with no text, and "space" width
item_gap = 8;
row_gap = 8;
// Measured outline of each icon: [name, xmin, ymin, xmax, ymax] (filled in by the app)
icon_bbox = [];
// Wrap text that would push a row past max_sign_len
wrap_text    = false;
max_sign_len = 1e9;

/* Text format */
text_font = "wickliffe sans:style=Medium";
text_size = 8;
text_raise_height = 0.6;
text_braille_gap = 8;

/* Sign */
plate_thickness = 2;
padding = 10;
plate_corner_radius = 10;

/* Braille */
braille_dot_diameter = 1.4;
braille_dot_height = 0.6;
braille_dot_spacing = 2.4;
braille_cell_spacing = 6.0;

// stop each included file drawing its own sign
standalone        = false;
unisex_standalone = false;
$fn = 32;

include <text.scad>

//string helpers (substring is also used by text.scad)
function join_strings(strings, index = 0) =
    index >= len(strings) ? ""
    : str(strings[index], join_strings(strings, index + 1));
function substring(source, start, length) =
    length <= 0 ? ""
    : join_strings([for (index = [start : start + length - 1]) source[index]]);
function is_separator(character) = character == " " || character == ",";
function split_items(source, index = 0, word_start = 0, results = []) =
    index >= len(source)
        ? (index > word_start ? concat(results, [substring(source, word_start, index - word_start)]) : results)
    : is_separator(source[index])
        ? split_items(source, index + 1, index + 1, index > word_start ? concat(results, [substring(source, word_start, index - word_start)]) : results)
    : split_items(source, index + 1, word_start, results);
function sum_list(values, index = 0) =
    index >= len(values) ? 0
    : values[index] + sum_list(values, index + 1);

texts = concat([english_text, english_text_2, english_text_3, english_text_4], extra_english_texts);

//parse rows into items
// an item is [name, text_number] (+ max width when wrap_text is on)
function is_digit(character) = len(search(character, "0123456789")) > 0;
// index where the trailing digits of name start (len(name) if there are none)
function find_trailing_digits_start(name, index) =
    index > 0 && is_digit(name[index - 1]) ? find_trailing_digits_start(name, index - 1)
    : index;
function string_to_number(digits, index = 0, total = 0) =
    index >= len(digits) ? total
    : string_to_number(digits, index + 1, total * 10 + search(digits[index], "0123456789")[0]);

function parse_item(token) =
    let(digit_start = find_trailing_digits_start(token, len(token)),
        has_number = digit_start < len(token) && digit_start > 0)
    has_number
        ? [substring(token, 0, digit_start), string_to_number(substring(token, digit_start, len(token) - digit_start))]
        : [token, 1];

function is_text_item(item) = item[0] == "text" || item[0] == "braille";
function item_text(item) = texts[item[1] - 1];
function item_max_width(item) = is_undef(item[2]) ? 1e9 : item[2];

function parse_row(row_string) = [for (token = split_items(row_string)) let(item = parse_item(token))
    if (!is_text_item(item) || len(item_text(item)) > 0) item];

//sizes
// Height of the icons in a row: the height of the row's text (text + gap + braille).
// Rows with no text use default_icon_size.
function row_icon_height(row) =
    let(text_heights = [for (item = row) if (is_text_item(item)) wrapped_block_height(item_text(item), 1e9)])
    len(text_heights) > 0 ? max(text_heights) : default_icon_size;

// Outline of an icon [xmin, ymin, xmax, ymax]; the whole 100 x 100 box if it has not been measured
function icon_bounds(name) =
    let(matches = [for (entry = icon_bbox) if (entry[0] == name) entry])
    len(matches) > 0 && matches[0][4] > matches[0][2]
        ? [matches[0][1], matches[0][2], matches[0][3], matches[0][4]]
        : [-50, -50, 50, 50];
function icon_width(name, icon_h) = let(bounds = icon_bounds(name)) (bounds[2] - bounds[0]) * icon_h / (bounds[3] - bounds[1]);

// icon_h = icon height for the row the item is in
function item_width(item, icon_h) =
    item[0] == "braille" ? widest_braille_line(item_text(item), item_max_width(item))
    : item[0] == "text" ? max(widest_wrapped_line(item_text(item), item_max_width(item)), widest_braille_line(item_text(item), item_max_width(item)))
    : item[0] == "space" ? default_icon_size
    : icon_width(item[0], icon_h);

function item_height(item, icon_h) =
    item[0] == "braille" ? wrapped_braille_height(item_text(item), item_max_width(item))
    : item[0] == "text" ? wrapped_block_height(item_text(item), item_max_width(item))
    : item[0] == "space" ? 0
    : icon_h;

function row_height(row) = let(icon_h = row_icon_height(row)) max([for (item = row) item_height(item, icon_h)]);

// Add the width each item may use: max length - borders - the other items in the row
function add_wrap_widths(row_items) =
    !wrap_text ? row_items
    : [for (index = [0 : len(row_items) - 1])
        concat(row_items[index], [max(max_sign_len - 2 * padding - item_gap * (len(row_items) - 1)
            - sum_list([for (other_index = [0 : len(row_items) - 1]) if (other_index != index) item_width(row_items[other_index], row_icon_height(row_items))]), 3 * text_size)])];

sign_rows = [for (row_string = extra_rows) let(row_items = parse_row(row_string)) if (len(row_items) > 0) add_wrap_widths(row_items)];

// Icons at the end of a row can be pinned to the right edge (icons_right)
function is_icon_item(item) = !is_text_item(item) && item[0] != "space";
// index of the first pinned item in a row (len(row) if none are pinned)
function pin_start(row, index = undef) =
    let(i = is_undef(index) ? len(row) : index)
    icons_right && i > 0 && is_icon_item(row[i - 1]) ? pin_start(row, i - 1) : i;

// Columns: the item in position c of every row starts at the same x,
// after the widest item of the columns before it. Pinned icons are not part of any column.
column_count = len(sign_rows) > 0 ? max([for (row = sign_rows) pin_start(row)]) : 0;
column_widths = column_count > 0
    ? [for (column = [0 : column_count - 1]) max([for (row = sign_rows) if (pin_start(row) > column) item_width(row[column], row_icon_height(row))])]
    : [];

function column_x(index) =
    index == 0 ? 0
    : sum_list([for (previous = [0 : index - 1]) column_widths[previous]]) + item_gap * index;
// width of the items that are in columns
function body_width(row) = let(n = pin_start(row))
    n == 0 ? 0 : column_x(n - 1) + item_width(row[n - 1], row_icon_height(row));
// width of the pinned items from position "from" to the end of the row
function pinned_width(row, from) =
    from >= len(row) ? 0
    : sum_list([for (i = [from : len(row) - 1]) item_width(row[i], row_icon_height(row))]) + item_gap * (len(row) - 1 - from);
function row_width(row) = let(body = body_width(row), pinned = pinned_width(row, pin_start(row)))
    body + pinned + (body > 0 && pinned > 0 ? item_gap : 0);

content_width = len(sign_rows) > 0 ? max([for (row = sign_rows) row_width(row)]) : 0;

// where a row's column items start, measured from the left padding
function row_start(row) = let(spare = content_width - row_width(row))
    pin_start(row) == 0 || row_align == "left" ? 0
    : row_align == "right" ? spare
    : spare / 2;
function item_x_offset(row, index) =
    index < pin_start(row) ? column_x(index)
    : content_width - pinned_width(row, index) - row_start(row);

content_height = len(sign_rows) > 0
    ? sum_list([for (row = sign_rows) row_height(row)]) + row_gap * (len(sign_rows) - 1)
    : 0;

sign_width = content_width + padding * 2;
sign_height = content_height + padding * 2;

//positions
function row_bottom_y(row_index) =
    sign_height - padding
    - (row_index == 0 ? 0 : sum_list([for (previous = [0 : row_index - 1]) row_height(sign_rows[previous])]) + row_index * row_gap)
    - row_height(sign_rows[row_index]);

function row_left_x(row_index) = padding + row_start(sign_rows[row_index]);

//pieces
// Icons are drawn inside a 100 x 100 box centred on 0,0
// NOTE: the app injects SVG icons by finding the "else echo" line below - don't reword it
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

// Draw an icon so its outline is target_height tall with its lower-left corner at 0,0
module draw_icon(name, target_height) {
    bounds = icon_bounds(name);
    scale_factor = target_height / (bounds[3] - bounds[1]);
    translate([-bounds[0] * scale_factor, -bounds[1] * scale_factor, 0])
        linear_extrude(icon_height)
            scale(scale_factor) icon_2d(name);
}

// Draw one item with its lower-left corner at 0,0
module draw_item(item, icon_h) {
    if (item[0] == "braille")
        translate([braille_dot_diameter / 2, braille_dot_diameter / 2, 0])
            draw_wrapped_braille(item_text(item), item_max_width(item));
    else if (item[0] == "text")
        translate([-padding, -padding])
            draw_language_block(item_text(item), padding, item_max_width(item));
    else if (item[0] != "space")
        draw_icon(item[0], icon_h);
}

// The app cuts the file at the marker below and adds its own geometry, so keep this line.
// Multi part sign export
