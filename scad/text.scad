include <braille_table.scad>

// Uses text_size, text_raise_height, padding, text_braille_gap, braille_dot_diameter, braille_dot_height, braille_dot_spacing and braille_cell_spacing from Sign_Maker.scad

function dot_x_offset(dot_number) =
  [
    if (dot_number > 3) braille_dot_spacing
    else 0
  ][0];

function dot_position(dot_number) = [ dot_x_offset(dot_number), (2 - ((dot_number - 1) % 3)) * braille_dot_spacing ];

// Dome only: flat side sits on the plate, nothing goes below it
module braille_dot() {
    radius = braille_dot_diameter / 2;
    scale([1, 1, braille_dot_height / radius])
        rotate_extrude()
            intersection() {
                circle(r = radius);
                square([radius, radius]);
            }
}

module draw_braille_line(content) {
    cells = braille_cells(content);
    if (len(cells) > 0) {
        for (cell_index = [0 : len(cells) - 1])
            for (dot_number = cells[cell_index])
                translate([cell_index * braille_cell_spacing + dot_position(dot_number)[0], dot_position(dot_number)[1], 0])
                    braille_dot();
    }
}

module rounded_plate(width, height, thickness, corner_radius) {
    safe_radius = min(corner_radius, min(width, height) / 2);   // stop radius exceeding half the plate
    if (safe_radius <= 0)
        cube([width, height, thickness]);
    else
        linear_extrude(thickness)
            hull()
                for (x = [safe_radius, width - safe_radius], y = [safe_radius, height - safe_radius])
                    translate([x, y]) circle(r = safe_radius);
}

//Text width estimate (scales with text_size; width table is Arial/Liberation Sans advance widths)
MEASURED_CHARACTERS = " abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.,-'():;_";
CHARACTER_WIDTHS = [278,
  556,556,500,556,556,278,556,556,222,222,500,222,833,556,556,556,556,333,500,278,556,500,722,500,500,500,
  667,667,722,722,667,611,778,722,278,500,667,556,833,722,778,667,778,722,667,611,722,667,944,667,667,611,
  556,556,556,556,556,556,556,556,556,556,
  278,278,333,191,333,333,278,278,556];
em_scale_factor = 1.4;   // OpenSCAD text size -> em height

function character_width(character) = let(matches = search(character, MEASURED_CHARACTERS)) [
    if (len(matches) > 0) CHARACTER_WIDTHS[matches[0]]
    else 600
][0];
function string_width_units(content) = [
    if (len(content) == 0) 0
    else [for (index = [0 : len(content) - 1]) character_width(content[index])] * [for (index = [0 : len(content) - 1]) 1]
][0];
function estimate_text_width(content) = string_width_units(content) / 1000 * text_size * em_scale_factor;

braille_height = 2 * braille_dot_spacing + braille_dot_diameter;
text_block_height   = text_size + text_braille_gap + braille_height;

// ---- text wrap (only does anything when W is smaller than the text; W = 1e9 means no limit) ----
wrapped_line_spacing = text_size * 1.3;   // distance between wrapped text lines
function split_words(source, index = 0, word_start = 0, results = []) = [
    if (index >= len(source)) [if (index > word_start) concat(results, [substring(source, word_start, index - word_start)]) else results][0]
    else if (source[index] == " ") split_words(source, index + 1, index + 1, [if (index > word_start) concat(results, [substring(source, word_start, index - word_start)]) else results][0])
    else split_words(source, index + 1, word_start, results)
][0];
function wrap_words(words, max_width, index = 0, current_line = "", lines = []) = [
    if (index >= len(words)) concat(lines, [current_line])
    else if (current_line == "") wrap_words(words, max_width, index + 1, words[index], lines)
    else if (estimate_text_width(str(current_line, " ", words[index])) <= max_width) wrap_words(words, max_width, index + 1, str(current_line, " ", words[index]), lines)
    else wrap_words(words, max_width, index + 1, words[index], concat(lines, [current_line]))
][0];
function wrap_lines(content, max_width) = [
    if (max_width >= 1e8 || len(split_words(content)) == 0) [content]
    else wrap_words(split_words(content), max_width)
][0];
function widest_wrapped_line(content, max_width) = max([for (line_text = wrap_lines(content, max_width)) estimate_text_width(line_text)]);
function wrapped_block_height(content, max_width) = text_block_height + (len(wrap_lines(content, max_width)) - 1) * wrapped_line_spacing;   // height of a wrapped block

// Text (wrapped into lines) with ONE braille line for the whole string underneath
module draw_language_block(content, bottom_y, max_width = 1e9) {
    if (len(content) > 0) {
        lines = wrap_lines(content, max_width);
        for (line_index = [0 : len(lines) - 1])
            translate([padding, bottom_y + braille_height + text_braille_gap + (len(lines) - 1 - line_index) * wrapped_line_spacing, 0])
                linear_extrude(text_raise_height) text(lines[line_index], size = text_size, font = text_font);

        translate([padding + braille_dot_diameter / 2, bottom_y + braille_dot_diameter / 2, 0])
            draw_braille_line(content);
    }
}
