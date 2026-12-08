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
//        space         = blank gap the width of icon_size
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
// Icon height (mm) - only used for rows with no text, and for "space"
icon_size = 40; // [10:1:120]
// Space between items in a row (mm)
gap = 8; // [0:1:40]
// Space between rows (mm)
row_gap = 8; // [0:1:40]

/* [Text Format] */
// Font size - the sign grows with it
text_size   = 8;   // [4:0.5:40]
// Height the letters stick up (mm)
text_height = 0.6; // [0.2:0.1:3]
// Space between the text and its braille (mm)
line_gap    = 8;   // [0:1:30]

/* [Sign] */
// Plate thickness (mm)
base_thick = 2;  // [1:0.5:10]
// Border around the content (mm)
padding    = 10; // [0:1:40]
// Rounded corner radius (mm)
corner_r   = 10; // [0:1:40]

/* [Braille] */
// Dot diameter (mm)
dot_d  = 1.4; // [0.8:0.1:2.5]
// Dot height (mm)
dot_h  = 0.6; // [0.2:0.1:1.5]
// Spacing between dots in a cell (mm)
dot_sp = 2.4; // [1.5:0.1:4]
// Cell to cell spacing (mm)
cell_w = 6.0; // [4:0.1:10]

/* [Hidden] */
// Texts and rows beyond the 4 texts / 8 rows above (filled in by the Sign Designer app)
extra_english_texts = [];
extra_maori_texts   = [];
extra_rows          = [];
// Measured outline of each icon: [name, xmin, ymin, xmax, ymax] in icon units (filled in by the app)
icon_bbox = [];
// Text wrap: when on, text that would push a row past max_sign_len wraps at a space, with all its braille on one line underneath (filled in by the app)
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
function join(l, i = 0) = [
    if (i >= len(l)) ""
    else str(l[i], join(l, i + 1))
][0];
function substr(s, a, n) = [
    if (n <= 0) ""
    else join([for (k = [a : a + n - 1]) s[k]])
][0];
function is_sep(c) = c == " " || c == ",";
function split(s, i = 0, st = 0, acc = []) = [
    if (i >= len(s)) [if (i > st) concat(acc, [substr(s, st, i - st)]) else acc][0]
    else if (is_sep(s[i])) split(s, i + 1, i + 1, [if (i > st) concat(acc, [substr(s, st, i - st)]) else acc][0])
    else split(s, i + 1, st, acc)
][0];
function sumv(v, i = 0) = [
    if (i >= len(v)) 0
    else v[i] + sumv(v, i + 1)
][0];

//presets - lowkey rubbish
rows_raw = [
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

function lang_text(l, b = 1) = [
    if (l == "english") english_texts[b - 1]
    else maori_texts[b - 1]
][0];
function lang_w(l, b = 1, W = 1e9) = max(text_w_max(lang_text(l, b), W), len(braille_cells(lang_text(l, b))) * cell_w);

pitch = block_h + line_gap;// distance between language blocks

function langs_of(b) = [for (l = language_order) if (len(lang_text(l, b)) > 0) l];
function text_w_of(b, W = 1e9) = [
    if (len(langs_of(b)) > 0) max([for (l = langs_of(b)) lang_w(l, b, W)])
    else 0
][0];
function text_h_of(b, W = 1e9) = [
    if (len(langs_of(b)) > 0) sumv([for (l = langs_of(b)) block_hn(lang_text(l, b), W)]) + (len(langs_of(b)) - 1) * line_gap
    else 0
][0];

room_w = max(text_w_est(room_number), len(braille_cells(room_number)) * cell_w);

//parse rows into items 
// an item is [name, with_room_under, text_number]
function plus_at(t) = let(f = [for (k = [0 : len(t) - 1]) if (t[k] == "+") k]) [
    if (len(f) > 0) f[0]
    else -1
][0];
function is_digit(c) = len(search(c, "0123456789")) > 0;
// index where the trailing digits of nm start (len(nm) if there are none)
function digits_start(nm, k) = [
    if (k > 0 && is_digit(nm[k - 1])) digits_start(nm, k - 1)
    else k
][0];
function str2num(s, i = 0, acc = 0) = [
    if (i >= len(s)) acc
    else str2num(s, i + 1, acc * 10 + search(s[i], "0123456789")[0])
][0];

function parse_item(t) =
    let(p = plus_at(t),
        nm = [if (p >= 0) substr(t, 0, p) else t][0],
        suffix = [if (p >= 0) substr(t, p + 1, len(t) - p - 1) else ""][0],
        L = len(nm),
        ds = [if (L > 1) digits_start(nm, L) else L][0],
        has_d = ds < L && ds > 0)
    [[if (has_d) substr(nm, 0, ds) else nm][0],
     suffix == "room" && len(room_number) > 0,
     [if (has_d) str2num(substr(nm, ds, L - ds)) else 1][0]];

function item_ok(it) = [
    if (it[0] == "text") len(langs_of(it[2])) > 0
    else if (it[0] == "maori") len(lang_text("maori", it[2])) > 0
    else if (it[0] == "english") len(lang_text("english", it[2])) > 0
    else if (it[0] == "room") len(room_number) > 0
    else true
][0];

function parse_row(r) = [for (t = split(r)) let(it = parse_item(t)) if (item_ok(it)) it];

// Item 4th value = width the item may use (only set when wrap_text is on): max length - borders - the other items in the row
function wrap_row(pr) = [
    if (!wrap_text) pr
    else [for (i = [0 : len(pr) - 1])
        concat(pr[i], [max(max_sign_len - 2 * padding - gap * (len(pr) - 1)
            - sumv([for (j = [0 : len(pr) - 1]) if (j != i) iw(pr[j], row_icon_h(pr))]), 3 * text_size)])]
][0];
function itw(it) = [
    if (is_undef(it[3])) 1e9
    else it[3]
][0];

sign_rows = [for (r = rows_raw) let(pr = parse_row(r)) if (len(pr) > 0) wrap_row(pr)];

//sizes 
function is_lang(n) = n == "maori" || n == "english";

function is_textual(it) = it[0] == "text" || is_lang(it[0]) || it[0] == "room";
function textual_h(it) = [
    if (it[0] == "text") text_h_of(it[2])
    else block_h
][0];

// Height of the icons in a row: the height of the row's text (text + gap + braille).
// Rows with no text use icon_size.
function row_icon_h(r) =
    let(hs = [for (it = r) if (is_textual(it)) textual_h(it)])
    [
        if (len(hs) > 0) max(hs)
        else icon_size
    ][0];

// Outline of an icon [xmin, ymin, xmax, ymax]; the whole 100 x 100 box if it has not been measured
function icon_bb(name) =
    let(f = [for (e = icon_bbox) if (e[0] == name) e])
    [
        if (len(f) > 0 && f[0][4] > f[0][2]) [f[0][1], f[0][2], f[0][3], f[0][4]]
        else [-50, -50, 50, 50]
    ][0];
function icon_w(name, hs) = let(b = icon_bb(name)) (b[2] - b[0]) * hs / (b[3] - b[1]);

// hs = icon height for the row the item is in
function iw(it, hs) = [
    if (it[0] == "text") text_w_of(it[2], itw(it))
    else if (is_lang(it[0])) lang_w(it[0], it[2], itw(it))
    else if (it[0] == "room") room_w
    else if (it[0] == "space") icon_size
    else if (it[1]) max(icon_w(it[0], hs), room_w)
    else icon_w(it[0], hs)
][0];

function ih(it, hs) = [
    if (it[0] == "text") text_h_of(it[2], itw(it))
    else if (is_lang(it[0])) block_hn(lang_text(it[0], it[2]), itw(it))
    else if (it[0] == "room") block_h
    else if (it[0] == "space") 0
    else if (it[1]) hs + gap + block_h
    else hs
][0];

function row_h(r) = let(hs = row_icon_h(r)) max([for (it = r) ih(it, hs)]);

// Columns: the item in position c of every row starts at the same x,
// after the widest item of the columns before it.
ncols = [
    if (len(sign_rows) > 0) max([for (r = sign_rows) len(r)])
    else 0
][0];
col_ws = [
    if (ncols > 0) [for (c = [0 : ncols - 1]) max([for (r = sign_rows) if (len(r) > c) iw(r[c], row_icon_h(r))])]
    else []
][0];

function item_x(r, i) = [
    if (i == 0) 0
    else sumv([for (j = [0 : i - 1]) col_ws[j]]) + gap * i
][0];
function row_w(r) = item_x(r, len(r) - 1) + iw(r[len(r) - 1], row_icon_h(r));

stack_w = [
    if (len(sign_rows) > 0) max([for (r = sign_rows) row_w(r)])
    else 0
][0];
stack_h = [
    if (len(sign_rows) > 0) sumv([for (r = sign_rows) row_h(r)]) + row_gap * (len(sign_rows) - 1)
    else 0
][0];

sw = stack_w + padding * 2;// sign width
sh = stack_h + padding * 2;// sign height

//positions 
function row_bottom(k) =
    sh - padding
    - [if (k == 0) 0 else sumv([for (j = [0 : k - 1]) row_h(sign_rows[j])]) + k * row_gap][0]
    - row_h(sign_rows[k]);

function row_x(k) = [
    if (row_align == "left") padding
    else if (row_align == "right") padding + stack_w - row_w(sign_rows[k])
    else padding + (stack_w - row_w(sign_rows[k])) / 2
][0];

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
module text_block(b, W = 1e9) {
    ls = langs_of(b);
    translate([-padding, -padding])
        for (i = [0 : len(ls) - 1])
            language_block(lang_text(ls[i], b),
                padding + sumv([for (j = [0 : len(ls) - 1]) if (j > i) block_hn(lang_text(ls[j], b), W) + line_gap]), W);
}

// One string + its braille, lower-left corner at 0,0
module single_block(s, W = 1e9) {
    translate([-padding, -padding])
        language_block(s, padding, W);
}

// Draw an icon so its outline is h tall with its lower-left corner at x, y
module icon_at(name, x, y, h) {
    bb = icon_bb(name);
    s = h / (bb[3] - bb[1]);
    translate([x - bb[0] * s, y - bb[1] * s, 0])
        linear_extrude(icon_height)
            scale(s) icon_2d(name);
}

// Draw one item with its lower-left corner at 0,0
module draw_item(it, hs) {
    w = iw(it, hs);
    if      (it[0] == "text")    text_block(it[2], itw(it));
    else if (is_lang(it[0]))     single_block(lang_text(it[0], it[2]), itw(it));
    else if (it[0] == "room")    single_block(room_number);
    else if (it[0] == "space")   { }
    else if (it[1]) {
        icon_at(it[0], (w - icon_w(it[0], hs)) / 2, block_h + gap, hs);
        translate([(w - room_w) / 2, 0, 0]) single_block(room_number);
    }
    else icon_at(it[0], 0, 0, hs);
}

//Multi part sign export
// Keep the backing plate as one object and all raised details as a second object.

// Object 1: backing plate
if (export_base && len(sign_rows) > 0)
    color("blue")
        rounded_plate(sw, sh, base_thick, corner_r);

// Object 2: raised text, icons and Braille
if (export_details && len(sign_rows) > 0)
    color("white")
        translate([0, 0, base_thick])
            union()
                for (k = [0 : len(sign_rows) - 1])
                    for (i = [0 : len(sign_rows[k]) - 1]) {
                        it = sign_rows[k][i];
                        hs = row_icon_h(sign_rows[k]);
                        translate([
                            row_x(k) + item_x(sign_rows[k], i),
                            row_bottom(k) + (row_h(sign_rows[k]) - ih(it, hs)) / 2,
                            0
                        ])
                            draw_item(it, hs);
                    }