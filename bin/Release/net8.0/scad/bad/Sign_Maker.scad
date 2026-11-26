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
//        text1..text4  = that text's Maori + braille + English + braille (order set by language_mode)
//        maori1..maori4, english1..english4 = just that one language + braille
//        text          = same as text1 (likewise maori, english)
//        space         = blank gap the width of an icon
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
// Icon box size (mm)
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
standalone        = false; // stop each file drawing its own sign
unisex_standalone = false;
$fn = 32;

//===========Options End=================================================

include <text.scad>

//string helpers 
function join(l, i = 0) = i >= len(l) ? "" : str(l[i], join(l, i + 1));
function substr(s, a, n) = n <= 0 ? "" : join([for (k = [a : a + n - 1]) s[k]]);
function is_sep(c) = c == " " || c == ",";
function split(s, i = 0, st = 0, acc = []) =
    i >= len(s) ? (i > st ? concat(acc, [substr(s, st, i - st)]) : acc)
    : is_sep(s[i]) ? split(s, i + 1, i + 1, i > st ? concat(acc, [substr(s, st, i - st)]) : acc)
    : split(s, i + 1, st, acc);
function sumv(v, i = 0) = i >= len(v) ? 0 : v[i] + sumv(v, i + 1);

//presets - lowkey rubbish
rows_raw =
    layout_preset == "icon_beside_text"        ? [str(preset_icon_1, "+room text1"), "", "", ""] :
    layout_preset == "icons_room_over_text"    ? [str(preset_icon_1, " ", preset_icon_2, " room"), "text1", "", ""] :
    layout_preset == "icon_room_over_english"  ? [str(preset_icon_1, " room"), "english1", "", ""] :
    layout_preset == "text_over_icons"         ? ["text1", str(preset_icon_1, " ", preset_icon_2, " ", preset_icon_3), "", ""] :
                                                 [row_1, row_2, row_3, row_4, row_5, row_6, row_7, row_8];

//language blocks (text 1..4)
language_order = [
    if      (language_mode == "english_top")  ["english", "maori"]
    else if (language_mode == "english_only") ["english"]
    else if (language_mode == "maori_only")   ["maori"]
    else                                      ["maori", "english"]
][0];

function lang_text(l, b = 1) =
    l == "english" ? [english_text, english_text_2, english_text_3, english_text_4][b - 1]
                   : [maori_text,   maori_text_2,   maori_text_3,   maori_text_4][b - 1];
function lang_w(l, b = 1) = max(text_w_est(lang_text(l, b)), len(braille_cells(lang_text(l, b))) * cell_w);

pitch = block_h + line_gap;// distance between language blocks

function langs_of(b) = [for (l = language_order) if (len(lang_text(l, b)) > 0) l];
function text_w_of(b) = len(langs_of(b)) > 0 ? max([for (l = langs_of(b)) lang_w(l, b)]) : 0;
function text_h_of(b) = len(langs_of(b)) > 0 ? len(langs_of(b)) * block_h + (len(langs_of(b)) - 1) * line_gap : 0;

room_w = max(text_w_est(room_number), len(braille_cells(room_number)) * cell_w);

//parse rows into items 
// an item is [name, with_room_under, text_number]
function plus_at(t) = let(f = [for (k = [0 : len(t) - 1]) if (t[k] == "+") k]) len(f) > 0 ? f[0] : -1;
function parse_item(t) =
    let(p = plus_at(t),
        nm = p >= 0 ? substr(t, 0, p) : t,
        suffix = p >= 0 ? substr(t, p + 1, len(t) - p - 1) : "",
        L = len(nm),
        d = L > 1 ? search(nm[L - 1], "1234") : [],
        has_d = len(d) > 0)
    [has_d ? substr(nm, 0, L - 1) : nm,
     suffix == "room" && len(room_number) > 0,
     has_d ? d[0] + 1 : 1];

function item_ok(it) =
    it[0] == "text"    ? len(langs_of(it[2])) > 0 :
    it[0] == "maori"   ? len(lang_text("maori", it[2])) > 0 :
    it[0] == "english" ? len(lang_text("english", it[2])) > 0 :
    it[0] == "room"    ? len(room_number) > 0 :
    true;

function parse_row(r) = [for (t = split(r)) let(it = parse_item(t)) if (item_ok(it)) it];

sign_rows = [for (r = rows_raw) let(pr = parse_row(r)) if (len(pr) > 0) pr];

//sizes 
function is_lang(n) = n == "maori" || n == "english";

function iw(it) =
    it[0] == "text"  ? text_w_of(it[2]) :
    is_lang(it[0])   ? lang_w(it[0], it[2]) :
    it[0] == "room"  ? room_w :
    it[0] == "space" ? icon_size :
    it[1]            ? max(icon_size, room_w) : icon_size;

function ih(it) =
    it[0] == "text"  ? text_h_of(it[2]) :
    is_lang(it[0])   ? block_h :
    it[0] == "room"  ? block_h :
    it[0] == "space" ? 0 :
    it[1]            ? icon_size + gap + block_h : icon_size;

function row_w(r) = sumv([for (it = r) iw(it)]) + gap * (len(r) - 1);
function row_h(r) = max([for (it = r) ih(it)]);

stack_w = len(sign_rows) > 0 ? max([for (r = sign_rows) row_w(r)]) : 0;
stack_h = len(sign_rows) > 0 ? sumv([for (r = sign_rows) row_h(r)]) + row_gap * (len(sign_rows) - 1) : 0;

sw = stack_w + padding * 2;// sign width
sh = stack_h + padding * 2;// sign height

//positions 
function row_bottom(k) =
    sh - padding
    - (k == 0 ? 0 : sumv([for (j = [0 : k - 1]) row_h(sign_rows[j])]) + k * row_gap)
    - row_h(sign_rows[k]);

function row_x(k) =
    row_align == "left"  ? padding :
    row_align == "right" ? padding + stack_w - row_w(sign_rows[k]) :
                           padding + (stack_w - row_w(sign_rows[k])) / 2;

function item_x(r, i) = i == 0 ? 0 : sumv([for (j = [0 : i - 1]) iw(r[j])]) + gap * i;

//pieces 
// Icons live in a 100 x 100 box centred on 0,0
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
module text_block(b) {
    ls = langs_of(b);
    translate([-padding, -padding])
        for (i = [0 : len(ls) - 1])
            language_block(lang_text(ls[i], b), padding + (len(ls) - 1 - i) * pitch);
}

// One string + its braille, lower-left corner at 0,0
module single_block(s) {
    translate([-padding, -padding])
        language_block(s, padding);
}

module icon_at(name, x, y) {
    translate([x, y, 0])
        linear_extrude(icon_t)
            scale(icon_size / 100) icon_2d(name);
}

// Draw one item with its lower-left corner at 0,0
module draw_item(it) {
    w = iw(it);
    if      (it[0] == "text")    text_block(it[2]);
    else if (is_lang(it[0]))     single_block(lang_text(it[0], it[2]));
    else if (it[0] == "room")    single_block(room_number);
    else if (it[0] == "space")   { }
    else if (it[1]) {
        icon_at(it[0], w / 2, block_h + gap + icon_size / 2);
        translate([(w - room_w) / 2, 0, 0]) single_block(room_number);
    }
    else icon_at(it[0], w / 2, icon_size / 2);
}

//  sign 
if (len(sign_rows) > 0) {
    color("blue") rounded_plate(sw, sh, base_thick, corner_r);

    color("white") translate([0, 0, base_thick])
        for (k = [0 : len(sign_rows) - 1])
            for (i = [0 : len(sign_rows[k]) - 1]) {
                it = sign_rows[k][i];
                translate([row_x(k) + item_x(sign_rows[k], i),
                           row_bottom(k) + (row_h(sign_rows[k]) - ih(it)) / 2, 0])
                    draw_item(it);
            }
}
