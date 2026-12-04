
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
PUNCTUATION = ",;:-'()_.";
PUNCTUATION_CELLS = [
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
function find_char_index(current, set) =
  let(r = search(current, set))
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
    current = s[i],
    previous = prev_char(s, i),
    lower_index = find_char_index(c, LETTERS),
    upper_index = find_char_index(c, UPPER),
    digit_index = find_char_index(c, DIGITS),
    punctuation_index = find_char_index(c, PUNCTUATION),
    macron_index = find_char_index(c, MACRON_CHARS),
    previous_is_digit = find_char_index(p, DIGITS) >= 0,
    opening_context = (i == 0 || previous == " " || previous == "(" )
  )
  [
    if (lower_index >= 0 && lower_index <= 9 && previous_is_digit)
      [LETTER_SIGN, LETTER_DOTS[lower_index]]
      
    else if (lower_index >= 0)
      [LETTER_DOTS[lower_index]]
      
    else if (upper_index >= 0)
      [CAPITAL_SIGN, LETTER_DOTS[upper_index]]
      
    else if (digit_index >= 0 && previous_is_digit)
      [LETTER_DOTS[digit_index]]
      
    else if (digit_index >= 0)
      [NUMBER_SIGN, LETTER_DOTS[digit_index]]
      
    else if (punctuation_index >= 0)
      PUNCTUATION_CELLS[punctuation_index]
      
    else if (c == "\"" && opening_context)
      QUOTE_OPEN
      
    else if (current == "\"")
      QUOTE_CLOSE
      
    else if (current == "“")
      QUOTE_OPEN
      
    else if (current == "”")
      QUOTE_CLOSE
      
    else if (macron_index >= 5)
      [CAPITAL_SIGN, MACRON_SIGN, LETTER_DOTS[find_char_index(MACRON_BASE[macron_index], UPPER)]]
      
    else if (macron_index >= 0)
      [MACRON_SIGN, LETTER_DOTS[find_char_index(MACRON_BASE[macron_index], LETTERS)]]
      
    else if (current == " ")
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