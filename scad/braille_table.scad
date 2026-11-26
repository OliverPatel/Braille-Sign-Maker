
//braille map/key

LETTERS = "abcdefghijklmnopqrstuvwxyz";
LETTER_DOTS = [
  [1],//a
  [1,2],//b
  [1,4],//c
  [1,4,5],//d
  [1,5],//e
  [1,2,4],//f
  [1,2,4,5],//g
  [1,2,5],//h
  [2,4],//i
  [2,4,5],//j
  [1,3],//k
  [1,2,3],//l
  [1,3,4],//m
  [1,3,4,5],//n
  [1,3,5],//o
  [1,2,3,4],//p
  [1,2,3,4,5],//q
  [1,2,3,5],//r
  [2,3,4],//s
  [2,3,4,5],//t
  [1,3,6],//u
  [1,2,3,6],//v
  [2,4,5,6],//w
  [1,3,4,6],//x
  [1,3,4,5,6],//y
  [1,3,5,6]//z
];
UPPER = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";

//0-9
DIGITS = "1234567890";
NUMBER_SIGN  = [3,4,5,6];
CAPITAL_SIGN = [6];
LETTER_SIGN = [5,6];

//Punctuation
PUNCT = ",;:-'()_.";
PUNCT_CELLS = [
  [[2]],            // ,
  [[2,3]],          // ;
  [[2,5]],          // :
  [[3,6]],          // -
  [[3]],            // '
  [[5],[1,2,6]],    // (
  [[4,5],[3,4,5]],  // )
  [[4,5,6],[3,6]],  // _
  [[2,5,6]]         // .
];

QUOTE_OPEN  = [[2,3,6]];
QUOTE_CLOSE = [[3,5,6]];

//Macron vowel
MACRON_SIGN  = [4,5,6];
MACRON_CHARS = "āēīōūĀĒĪŌŪ";
MACRON_BASE  = "aeiouAEIOU";

//Helpers 
function idx(c, set) =
  let(r = search(c, set))
  [
    if (len(r) > 0) r[0]
    else -1
  ][0];

function prev_char(s, i) =
  [
    if (i > 0) s[i-1]
    else " "
  ][0];

function char_cells(s, i) =
  let(
    c = s[i],
    p = prev_char(s, i),
    li = idx(c, LETTERS),
    ui = idx(c, UPPER),
    di = idx(c, DIGITS),
    pi = idx(c, PUNCT),
    mi = idx(c, MACRON_CHARS),
    p_is_digit = idx(p, DIGITS) >= 0,
    open_ctx = (i == 0 || p == " " || p == "(" )
  )
  [
    if (li >= 0 && li <= 9 && p_is_digit)
      [LETTER_SIGN, LETTER_DOTS[li]]
    else if (li >= 0)
      [LETTER_DOTS[li]]
    else if (ui >= 0)
      [CAPITAL_SIGN, LETTER_DOTS[ui]]
    else if (di >= 0 && p_is_digit)
      [LETTER_DOTS[di]]
    else if (di >= 0)
      [NUMBER_SIGN, LETTER_DOTS[di]]
    else if (pi >= 0)
      PUNCT_CELLS[pi]
    else if (c == "\"" && open_ctx)
      QUOTE_OPEN
    else if (c == "\"")
      QUOTE_CLOSE
    else if (c == "“")
      QUOTE_OPEN
    else if (c == "”")
      QUOTE_CLOSE
    else if (mi >= 5)
      [CAPITAL_SIGN, MACRON_SIGN, LETTER_DOTS[idx(MACRON_BASE[mi], UPPER)]]
    else if (mi >= 0)
      [MACRON_SIGN, LETTER_DOTS[idx(MACRON_BASE[mi], LETTERS)]]
    else if (c == " ")
      [[]]// space = empty cell
    else
      [[]]// unknown character = blank cell
  ][0];

// Whole string 
function braille_cells(s) =
  [
    if (len(s) > 0)
      [for (i = [0 : len(s) - 1]) for (cell = char_cells(s, i)) cell]
    else
      []
  ][0];