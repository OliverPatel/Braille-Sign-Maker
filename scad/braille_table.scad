LOWERCASE_LETTERS = "abcdefghijklmnopqrstuvwxyz";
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
UPPERCASE_LETTERS = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";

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
function find_char_index(character, char_set) =
  let(matches = search(character, char_set))
  [
    if (len(matches) > 0) matches[0]
    else -1
  ][0];

function char_before(string, position) =
  [
    if (position > 0) string[position-1]
    else " "
  ][0];

// ---- Capitals (UEB section 8) ----
// One capital letter: capital sign before it.
// Two or more capital letters in a row: capitals word indicator (two capital signs) before them,
//   and a capitals terminator if a lowercase letter follows straight after.
// Three or more words in a row that are all capitals: capitals passage indicator (three capital signs)
//   before the first word and a capitals terminator after the last.
CAPITALS_TERMINATOR = [[6], [3]];

function is_capital_letter(character) =
  find_char_index(character, UPPERCASE_LETTERS) >= 0 || find_char_index(character, MACRON_CHARS) >= 5;

function is_lowercase_letter(character) =
  find_char_index(character, LOWERCASE_LETTERS) >= 0
  || (find_char_index(character, MACRON_CHARS) >= 0 && find_char_index(character, MACRON_CHARS) < 5);

// Number of capital letters in a row starting at position / ending at position
function capital_run_ahead(string, position) =
  position < len(string) && is_capital_letter(string[position]) ? 1 + capital_run_ahead(string, position + 1) : 0;
function capital_run_behind(string, position) =
  position >= 0 && is_capital_letter(string[position]) ? 1 + capital_run_behind(string, position - 1) : 0;

// Words (runs of characters between spaces) as [start, end) pairs
function word_bounds(string, position = 0, start = -1, bounds = []) =
  let(bounds_with_word = start >= 0 && (position >= len(string) || string[position] == " ") ? concat(bounds, [[start, position]]) : bounds)
  position >= len(string) ? bounds_with_word
  : string[position] == " " ? word_bounds(string, position + 1, -1, bounds_with_word)
  : word_bounds(string, position + 1, start >= 0 ? start : position, bounds_with_word);

function word_index_at(bounds, position) =
  [for (index = [0 : len(bounds) - 1]) if (position >= bounds[index][0] && position < bounds[index][1]) index][0];

// A word is fully capitalised when it has capital letters and no lowercase letters
function is_fully_capitalised(string, bound) =
  len([for (position = [bound[0] : bound[1] - 1]) if (is_capital_letter(string[position])) position]) > 0
  && len([for (position = [bound[0] : bound[1] - 1]) if (is_lowercase_letter(string[position])) position]) == 0;

// capitalised_flags has one true or false per word. A passage is 3 or more capitalised words in a row.
function capitalised_words_before(capitalised_flags, index) =
  index > 0 && capitalised_flags[index - 1] ? 1 + capitalised_words_before(capitalised_flags, index - 1) : 0;
function capitalised_words_after(capitalised_flags, index) =
  index < len(capitalised_flags) - 1 && capitalised_flags[index + 1] ? 1 + capitalised_words_after(capitalised_flags, index + 1) : 0;
function is_in_capitals_passage(capitalised_flags, index) =
  capitalised_flags[index]
  && capitalised_words_before(capitalised_flags, index) + 1 + capitalised_words_after(capitalised_flags, index) >= 3;

function first_capital_position(string, from, to) =
  from >= to ? undef
  : is_capital_letter(string[from]) ? from
  : first_capital_position(string, from + 1, to);
function last_letter_position(string, from, to) =
  to <= from ? undef
  : is_capital_letter(string[to - 1]) || is_lowercase_letter(string[to - 1]) ? to - 1
  : last_letter_position(string, from, to - 1);

// The cells that go in front of a capital letter: the capitals indicators
function capitals_prefix(string, position, bounds, capitalised_flags) =
  !is_capital_letter(string[position]) ? []
  : let(word = word_index_at(bounds, position))
    is_in_capitals_passage(capitalised_flags, word)
      ? (capitalised_words_before(capitalised_flags, word) == 0
          && position == first_capital_position(string, bounds[word][0], bounds[word][1])
          ? [CAPITAL_SIGN, CAPITAL_SIGN, CAPITAL_SIGN] : [])
    : capital_run_behind(string, position - 1) > 0 ? []
    : capital_run_ahead(string, position) >= 2 ? [CAPITAL_SIGN, CAPITAL_SIGN]
    : [CAPITAL_SIGN];

// The cells that go after a capital letter: the capitals terminator when it is needed
function capitals_suffix(string, position, bounds, capitalised_flags) =
  !is_capital_letter(string[position]) ? []
  : let(word = word_index_at(bounds, position))
    is_in_capitals_passage(capitalised_flags, word)
      ? (capitalised_words_after(capitalised_flags, word) == 0
          && position == last_letter_position(string, bounds[word][0], bounds[word][1])
          ? CAPITALS_TERMINATOR : [])
    : capital_run_behind(string, position) >= 2 && position + 1 < len(string) && is_lowercase_letter(string[position + 1])
      ? CAPITALS_TERMINATOR : [];

// The cells for the character itself (capital letters are drawn as plain letters, capitals_prefix adds the signs)
function base_cells(string, position) =
  let(
    current = string[position],
    previous = char_before(string, position),
    lower_index = find_char_index(current, LOWERCASE_LETTERS),
    upper_index = find_char_index(current, UPPERCASE_LETTERS),
    digit_index = find_char_index(current, DIGITS),
    punctuation_index = find_char_index(current, PUNCTUATION),
    macron_index = find_char_index(current, MACRON_CHARS),
    previous_is_digit = find_char_index(previous, DIGITS) >= 0,
    is_opening_context = (position == 0 || previous == " " || previous == "(" )
  )
  [
    if (lower_index >= 0 && lower_index <= 9 && previous_is_digit)
      [LETTER_SIGN, LETTER_DOTS[lower_index]]
    else if (lower_index >= 0)
      [LETTER_DOTS[lower_index]]
    else if (upper_index >= 0)
      [LETTER_DOTS[upper_index]]
    else if (digit_index >= 0 && previous_is_digit)
      [LETTER_DOTS[digit_index]]
    else if (digit_index >= 0)
      [NUMBER_SIGN, LETTER_DOTS[digit_index]]
    else if (punctuation_index >= 0)
      PUNCTUATION_CELLS[punctuation_index]
    else if (current == "\"" && is_opening_context)
      QUOTE_OPEN
    else if (current == "\"")
      QUOTE_CLOSE
    else if (current == "“")
      QUOTE_OPEN
    else if (current == "”")
      QUOTE_CLOSE
    else if (macron_index >= 5)
      [MACRON_SIGN, LETTER_DOTS[find_char_index(MACRON_BASE[macron_index], UPPERCASE_LETTERS)]]
    else if (macron_index >= 0)
      [MACRON_SIGN, LETTER_DOTS[find_char_index(MACRON_BASE[macron_index], LOWERCASE_LETTERS)]]
    else if (current == " ")
      [[]]// space = empty cell
    else
      [[]]// unknown character = blank cell
  ][0];

// Whole string
function braille_cells(string) =
  len(string) == 0 ? []
  : let(
      bounds = word_bounds(string),
      capitalised_flags = [for (bound = bounds) is_fully_capitalised(string, bound)]
    )
    [for (position = [0 : len(string) - 1])
      for (cell = concat(
        capitals_prefix(string, position, bounds, capitalised_flags),
        base_cells(string, position),
        capitals_suffix(string, position, bounds, capitalised_flags)
      )) cell];
