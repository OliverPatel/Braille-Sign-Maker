include <braille_table.scad>

// Uses text_size, text_font, text_raise_height, text_braille_gap, braille_dot_diameter, braille_dot_height,
// braille_dot_spacing, braille_cell_spacing and braille_indicator_diameter from Sign_Maker_Multicolor.scad

function dot_x_offset(dot_number) = dot_number > 3 ? braille_dot_spacing : 0;

function dot_position(dot_number) = [ dot_x_offset(dot_number), (2 - ((dot_number - 1) % 3)) * braille_dot_spacing ];

// Below are 2 modules for the braille domes. The top one gives the mesh of a perfect dome, but some 3D printers will struggle getting infinitely small and make it very sharp. So this is where the second module comes in, it creates the mesh of a perfect dome then cuts a little off the top so whent he 3D printer adds the sharp bit a perfect dome is made.

// Dome: flat side sits on the plate, nothing goes below it. Braille dots and indicators are both perfect domes.
//module braille_dome(diameter) {
//    radius = diameter / 2;
//    scale([1, 1, braille_dot_height / radius])
//        rotate_extrude()
//            intersection() {
//                circle(r = radius);
//                square([radius, radius]);
//            }
//}

// Dome with a flat-topped apex so the printer doesn't have to form a sharp point.
// flat_top_diameter controls how wide the flat is at the top.
module braille_dome(diameter, flat_top_diameter = 0.5) {
    radius = diameter / 2;
    z_scale = braille_dot_height / radius;

    // Height (on the unscaled sphere) where the circle's x-width equals the flat radius
    flat_r = flat_top_diameter / 2;
    cut_z = sqrt(radius * radius - flat_r * flat_r);

    scale([1, 1, z_scale])
        rotate_extrude()
            intersection() {
                circle(r = radius);
                square([radius, cut_z]);   // clips the top at cut_z instead of radius
            }
}

module braille_dot() {
    braille_dome(braille_dot_diameter);
}

// Half a dome with its flat side on x = 0, so it can sit against the left edge of the plate
module braille_indicator() {
    radius = braille_indicator_diameter / 2;
    intersection() {
        braille_dome(braille_indicator_diameter);
        translate([0, -radius, 0])
            cube([radius, braille_indicator_diameter, braille_dot_height + 1]);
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
    safe_radius = max(0, min(corner_radius, min(width, height) / 2 - 0.01));
    linear_extrude(thickness)
        offset(r = safe_radius)
            translate([safe_radius, safe_radius])
                square([width - 2 * safe_radius, height - 2 * safe_radius]);
}


//Text width measured from the chosen font (needs textmetrics: OpenSCAD 2021.01 does not have it)
function estimate_text_width(content) =
    len(content) == 0 ? 0 :
    let(metrics = textmetrics(content, size = text_size, font = text_font))
    metrics.position.x + metrics.size.x;

braille_height = 2 * braille_dot_spacing + braille_dot_diameter;

// ---- text wrap (only does anything when W is smaller than the text; W = 1e9 means no limit) ----
wrapped_line_spacing = text_size * 1.3;   // distance between wrapped text lines
function split_words(source, index = 0, word_start = 0, results = []) =
    let(results_with_word = index > word_start ? concat(results, [substring(source, word_start, index - word_start)]) : results)
    index >= len(source) ? results_with_word
    : source[index] == " " ? split_words(source, index + 1, index + 1, results_with_word)
    : split_words(source, index + 1, word_start, results);

// Greedy word wrap: line_width(line_text) measures a line, and a word goes on the current line while it still fits
function wrap_words(words, max_width, line_width, index = 0, current_line = "", lines = []) =
    index >= len(words) ? concat(lines, [current_line])
    : current_line == "" ? wrap_words(words, max_width, line_width, index + 1, words[index], lines)
    : line_width(str(current_line, " ", words[index])) <= max_width
        ? wrap_words(words, max_width, line_width, index + 1, str(current_line, " ", words[index]), lines)
    : wrap_words(words, max_width, line_width, index + 1, words[index], concat(lines, [current_line]));
function wrap_into_lines(content, max_width, line_width) =
    max_width >= 1e8 || len(split_words(content)) == 0 ? [content]
    : wrap_words(split_words(content), max_width, line_width);

function wrap_lines(content, max_width) = wrap_into_lines(content, max_width, function(line_text) estimate_text_width(line_text));
function widest_wrapped_line(content, max_width) = max([for (line_text = wrap_lines(content, max_width)) estimate_text_width(line_text)]);

// ---- braille wrap (same rule as the text) ----
braille_line_spacing = max(10, braille_height + braille_dot_spacing);   // distance between wrapped braille lines
function braille_width(content) = len(braille_cells(content)) * braille_cell_spacing;
function wrap_braille_lines(content, max_width) = wrap_into_lines(content, max_width, function(line_text) braille_width(line_text));
function widest_braille_line(content, max_width) = max([for (line_text = wrap_braille_lines(content, max_width)) braille_width(line_text)]);
function wrapped_braille_height(content, max_width) = braille_height + (len(wrap_braille_lines(content, max_width)) - 1) * braille_line_spacing;

// height of the text lines on their own
function wrapped_text_height(content, max_width) = text_size + (len(wrap_lines(content, max_width)) - 1) * wrapped_line_spacing;

// height of a whole block: text lines + gap + braille lines
function wrapped_block_height(content, max_width) = wrapped_text_height(content, max_width) + text_braille_gap + wrapped_braille_height(content, max_width);

// Braille lines, bottom line at y = 0, first line on top
module draw_braille_lines(lines) {
    for (line_index = [0 : len(lines) - 1])
        translate([0, (len(lines) - 1 - line_index) * braille_line_spacing, 0])
            draw_braille_line(lines[line_index]);
}

// Wrapped braille, bottom line at y = 0, first line on top
module draw_wrapped_braille(content, max_width = 1e9) {
    draw_braille_lines(wrap_braille_lines(content, max_width));
}

// Braille drawn the way draw_item draws it: its dots start half a dot in from the lower-left corner
module draw_braille_lines_in_block(lines) {
    translate([braille_dot_diameter / 2, braille_dot_diameter / 2, 0])
        draw_braille_lines(lines);
}

// One indicator in line with the middle row of dots of every braille line in a block of line_count lines.
// The block's lower-left corner is at 0,0 and the indicators are drawn on x = 0.
module draw_braille_indicators(line_count) {
    for (line_index = [0 : line_count - 1])
        translate([0, braille_dot_diameter / 2 + (line_count - 1 - line_index) * braille_line_spacing + braille_dot_spacing, 0])
            braille_indicator();
}

// Text (wrapped into lines), bottom line at y = bottom_y, first line on top
module draw_text_lines(content, max_width, bottom_y = 0) {
    lines = wrap_lines(content, max_width);
    for (line_index = [0 : len(lines) - 1])
        translate([0, bottom_y + (len(lines) - 1 - line_index) * wrapped_line_spacing, 0])
            linear_extrude(text_raise_height) text(lines[line_index], size = text_size, font = text_font);
}

// Text (wrapped into lines) with its braille (also wrapped) underneath, lower-left corner at 0,0
module draw_text_block(content, max_width = 1e9) {
    draw_text_lines(content, max_width, wrapped_braille_height(content, max_width) + text_braille_gap);
    draw_braille_lines_in_block(wrap_braille_lines(content, max_width));
}
