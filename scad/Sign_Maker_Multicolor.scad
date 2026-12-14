include <arrow.scad>
include <exit_sign.scad>
include <unisex_bathroom.scad>
include <wheelchair_accessible.scad>

// Declarations the app overrides with -D. These are read while the file loads, so they must exist.
texts = [];   // every text on the sign, in order
row_definitions = [];   // one string per row, e.g. "exit text1 arrow_left"
icons_right = false;
braille_at_bottom = false;   // true: all the braille goes in one block at the bottom left
braille_indicators = false;   // true: a half dome on the left edge beside every line of braille
default_icon_size = 40;
item_gap = 8;
row_gap = 8;
icon_bbox = [];
wrap_text    = false;
max_sign_len = 1e9;
text_font = "wickliffe sans:style=Medium";
text_size = 8;
text_braille_gap = 8;
padding = 10;
braille_dot_diameter = 1.4;
braille_dot_spacing = 2.4;
braille_cell_spacing = 6.0;
// stop each included file drawing its own plaque preview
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
function sum_list(values, index = 0) =
    index >= len(values) ? 0
    : values[index] + sum_list(values, index + 1);

// Alphabetical order for the braille block: ignores capitals, and a macron letter counts as its plain letter
function sort_key_character(character) =
    let(macron_index = find_char_index(character, MACRON_CHARS),
        plain = macron_index >= 0 ? MACRON_BASE[macron_index] : character)
    ord(plain) >= 65 && ord(plain) <= 90 ? chr(ord(plain) + 32) : plain;
function sort_key(content) =
    len(content) == 0 ? ""
    : join_strings([for (index = [0 : len(content) - 1]) sort_key_character(content[index])]);
// Quicksort that keeps equal strings in their original order
function sorted_alphabetically(strings) =
    len(strings) <= 1 ? strings
    : let(pivot = sort_key(strings[0]),
          others = [for (index = [1 : len(strings) - 1]) strings[index]])
      concat(
          sorted_alphabetically([for (other = others) if (sort_key(other) < pivot) other]),
          [strings[0]],
          sorted_alphabetically([for (other = others) if (sort_key(other) >= pivot) other])
      );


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

function parse_row(row_string) = [for (token = split_words(row_string)) parse_item(token)];

parsed_rows = [for (row_string = row_definitions) parse_row(row_string)];

// Braille at the bottom: text items lose their braille, braille-only items leave their rows
// (rows left empty disappear) and all the braille is gathered into one block in alphabetical order.
function without_braille_items(row) = [for (item = row) if (item[0] != "braille") item];
layout_rows = braille_at_bottom
    ? [for (row = parsed_rows) let(remaining = without_braille_items(row)) if (len(remaining) > 0) remaining]
    : parsed_rows;

braille_block_texts = braille_at_bottom
    ? sorted_alphabetically([for (row = parsed_rows) for (item = row) if (is_text_item(item)) item_text(item)])
    : [];
has_braille_block = len(braille_block_texts) > 0;
braille_block_max_width = wrap_text ? max(max_sign_len - 2 * padding, 3 * text_size) : 1e9;
braille_block_lines = [for (block_text = braille_block_texts) for (line = wrap_braille_lines(block_text, braille_block_max_width)) line];
braille_block_width = has_braille_block ? max([for (line = braille_block_lines) braille_width(line)]) : 0;
braille_block_height = has_braille_block ? braille_height + (len(braille_block_lines) - 1) * braille_line_spacing : 0;

//sizes
// Height of a text item on its own: just the text when the braille is at the bottom, otherwise text + gap + braille
function text_item_height(item, max_width) =
    braille_at_bottom ? wrapped_text_height(item_text(item), max_width)
    : wrapped_block_height(item_text(item), max_width);

// Height of the icons in a row: the height of the row's text.
// Rows with no text use default_icon_size.
function row_icon_height(row) =
    let(text_heights = [for (item = row) if (is_text_item(item)) text_item_height(item, 1e9)])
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
    : item[0] == "text" && braille_at_bottom ? widest_wrapped_line(item_text(item), item_max_width(item))
    : item[0] == "text" ? max(widest_wrapped_line(item_text(item), item_max_width(item)), widest_braille_line(item_text(item), item_max_width(item)))
    : item[0] == "space" ? default_icon_size
    : icon_width(item[0], icon_h);

function item_height(item, icon_h) =
    item[0] == "braille" ? wrapped_braille_height(item_text(item), item_max_width(item))
    : item[0] == "text" ? text_item_height(item, item_max_width(item))
    : item[0] == "space" ? 0
    : icon_h;

function row_height(row) = let(icon_h = row_icon_height(row)) max([for (item = row) item_height(item, icon_h)]);

// Add the width each item may use: max length - borders - the other items in the row
function add_wrap_widths(row_items) =
    !wrap_text ? row_items
    : [for (index = [0 : len(row_items) - 1])
        concat(row_items[index], [max(max_sign_len - 2 * padding - item_gap * (len(row_items) - 1)
            - sum_list([for (other_index = [0 : len(row_items) - 1]) if (other_index != index) item_width(row_items[other_index], row_icon_height(row_items))]), 3 * text_size)])];

sign_rows = [for (row = layout_rows) add_wrap_widths(row)];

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

rows_width = len(sign_rows) > 0 ? max([for (row = sign_rows) row_width(row)]) : 0;
content_width = max(rows_width, braille_block_width);

// where a row's column items start, measured from the left padding
function row_start(row) = let(spare = content_width - row_width(row))
    pin_start(row) == 0 || row_align == "left" ? 0
    : row_align == "right" ? spare
    : spare / 2;
function item_x_offset(row, index) =
    index < pin_start(row) ? column_x(index)
    : content_width - pinned_width(row, index) - row_start(row);

rows_height = len(sign_rows) > 0
    ? sum_list([for (row = sign_rows) row_height(row)]) + row_gap * (len(sign_rows) - 1)
    : 0;
content_height = rows_height + (has_braille_block ? braille_block_height + (len(sign_rows) > 0 ? row_gap : 0) : 0);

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
        draw_braille_lines_in_block(wrap_braille_lines(item_text(item), item_max_width(item)));
    else if (item[0] == "text" && braille_at_bottom)
        draw_text_lines(item_text(item), item_max_width(item));
    else if (item[0] == "text")
        draw_text_block(item_text(item), item_max_width(item));
    else if (item[0] != "space")
        draw_icon(item[0], icon_h);
}

// An indicator for every braille line of an item, with the item's lower-left corner at 0,0
module draw_item_indicators(item) {
    if (item[0] == "braille" || (item[0] == "text" && !braille_at_bottom))
        draw_braille_indicators(len(wrap_braille_lines(item_text(item), item_max_width(item))));
}

// Every item of every row. Each indicator is moved back to x = 0, the left edge of the plate.
module draw_rows() {
    if (len(sign_rows) > 0)
        for (row_index = [0 : len(sign_rows) - 1]) {
            row = sign_rows[row_index];
            icon_h = row_icon_height(row);
            for (item_index = [0 : len(row) - 1]) {
                item = row[item_index];
                item_x = row_left_x(row_index) + item_x_offset(row, item_index);
                translate([item_x, row_bottom_y(row_index) + (row_height(row) - item_height(item, icon_h)) / 2, 0]) {
                    draw_item(item, icon_h);
                    if (braille_indicators)
                        translate([-item_x, 0, 0]) draw_item_indicators(item);
                }
            }
        }
}

// All the braille together at the bottom left of the sign
module draw_braille_block() {
    if (has_braille_block)
        translate([padding, padding, 0]) {
            draw_braille_lines_in_block(braille_block_lines);
            if (braille_indicators)
                translate([-padding, 0, 0]) draw_braille_indicators(len(braille_block_lines));
        }
}

// The app renders these two parts separately: the backing plate and everything raised on it
module sign_plate() {
    if (len(sign_rows) > 0 || has_braille_block)
        rounded_plate(sign_width, sign_height, plate_thickness, plate_corner_radius);
}

module sign_details() {
    if (len(sign_rows) > 0 || has_braille_block)
        translate([0, 0, plate_thickness]) union() {
            draw_rows();
            draw_braille_block();
        }
}
