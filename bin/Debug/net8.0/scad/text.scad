include <braille_table.scad>

// Uses text_size, text_height, padding, line_gap, dot_d, dot_h, dot_sp and cell_w from Sign_Maker.scad

function dot_x(n) =
  [
    if (n > 3) dot_sp
    else 0
  ][0];

function dot_pos(n) = [ dot_x(n), (2 - ((n - 1) % 3)) * dot_sp ];

module braille_line(s) {
    cells = braille_cells(s);
    if (len(cells) > 0) {
        for (i = [0 : len(cells) - 1])
            for (d = cells[i])
                translate([i * cell_w + dot_pos(d)[0], dot_pos(d)[1], 0])
                    scale([1, 1, dot_h / (dot_d / 2)])
                        sphere(d = dot_d);
    }
}

module rounded_plate(w, h, t, r) {
    rr = min(r, min(w, h) / 2);   // stop radius exceeding half the plate
    if (rr <= 0)
        cube([w, h, t]);
    else
        linear_extrude(t)
            hull()
                for (x = [rr, w - rr], y = [rr, h - rr])
                    translate([x, y]) circle(r = rr);
}

//Text width estimate (scales with text_size; width table is Arial/Liberation Sans advance widths)
CHAR_CHARS = " abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.,-'():;_";
CHAR_W = [278,
  556,556,500,556,556,278,556,556,222,222,500,222,833,556,556,556,556,333,500,278,556,500,722,500,500,500,
  667,667,722,722,667,611,778,722,278,500,667,556,833,722,778,667,778,722,667,611,722,667,944,667,667,611,
  556,556,556,556,556,556,556,556,556,556,
  278,278,333,191,333,333,278,278,556];
em_factor = 1.4;   // OpenSCAD text size -> em height

function char_w(c) = let(i = search(c, CHAR_CHARS)) len(i) > 0 ? CHAR_W[i[0]] : 600;
function str_w(s) = len(s) == 0 ? 0 : [for (i = [0 : len(s) - 1]) char_w(s[i])] * [for (i = [0 : len(s) - 1]) 1];
function text_w_est(s) = str_w(s) / 1000 * text_size * em_factor;

braille_h = 2 * dot_sp + dot_d;
block_h   = text_size + line_gap + braille_h;

// One line of text with its braille underneath
module language_block(txt, base_y) {
    if (len(txt) > 0) {
        translate([padding, base_y + braille_h + line_gap, 0])
            linear_extrude(text_height) text(txt, size = text_size, font = "wickliffe sans:style=Medium");

        translate([padding + dot_d / 2, base_y + dot_d / 2, 0])
            braille_line(txt);
    }
}
