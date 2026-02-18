
# MLF: A DSL for Multi-part Lyrics

Rarely do pure text formats for lyrics representation support multi-part lyrics,
and also for graphical applications to visualize them. I attempt to implement
a domain specific language that is both easy to write for lyrics suppliers, and
easy to read for human and machine.

This repository contains a lexer and parser for this language (written in Python
with `lark` parser generator) and a visualizer and interpreter for this 
language that converts the AST into graphical representation (written in C# and
`Avalonia`.) Both of the framework used are capable for cross-platform runs.

![Example of the GUI interpreter on Windows](.github/release.png)

An example MLF file (you can find at `./tests/k626.mlf` within this repository) 
is visualized using the GUI application as above.

## Grammar

Here goes a minimal example of the format:

```raw
# preliminaries

title       : Requiem in D Minor, K. V. 626
composer    : W. A. Mozart
duration    : 2:0.0

//

[Soprano] ||| (4/4)                                          |: . . .         <tutti>  Re-      :|
[Alto]    ||| (4/4)                                          |: . <tutti> Re- -. qui-. em. ae-. :|
[Tenore]  ||| (4/4)                  . . .      <tutti> Re-  |: -. qui-. em. ae-.      ter- -   :|
[Basso]   ||| (4/4) <Adagio> . <tutti> Re- -. qui-. em. ae-. |: ter- -       nam,      ae-      :|

//

[Soprano]   | -. et. lux. per-. pe-. -.. tu-.. a, |||
[Alto]      | -. et. lux. per-. pe-. -.. tu-.. a, |||
[Tenore]    | -. et. lux. per-. pe-. -.. tu-.. a, |||
[Basso]     | -. et. lux. per-. pe-. -.. tu-.. a, |||

```

The file structure must compose of

- A preliminary section containing essential metadata of the lyrics parts, and
- One or more sections of staff lines

separated by system breaks `//`.

### Preliminary Section

A metadata line consists of a key and a value seperated by `:`, where sensible
keys be one of: `title`, `composer`, `conductor`, `orchestra`, `choral`, `soloist`,
`duration`, `mlf`, `discograph`, `release`, `track`, `label` and `tag`.

Values can be anything, if the value is longer than what seems to be elegant to
write in one line, `\` can be used to ignore line breaks.

### Staff Section

Each line of staff must start with **The Name of the Part** surrounded in square
brackets, followed by several measures. Measures must start and end with a barline.
The lexer requires that each element and barline must be separated by one or more
whitespaces. Possible barline forms can be: `|`, `||`, `|||`, `|:`, `:|`, `:||:`

There can be five types of elements in a measure:

- Syllables, by `[TEXT][-]?[.]+`. If this word does not end, write a `-` suffix,
  and the next syllable will be considered within the same word. `.` dots are
  for representation of duration in fractions of beat; A syllable with a beat in length
  do not need dot suffix, half a beat `.`, quarter a beat `..` etc.

- Rests, by `.[.]+`; Rest for one beat is written as `.`, half a beat `..`, 
  quarter a beat `...` *(these can be seen as `.`(rest) + `..`(1/4))* etc.

- Sustains, by `-[.]+`; Represent the previous syllable sustains to the current note.

- Expressions, `<[TEXT][:b|:i|:bi]?[!]?>`; for expression marks, tempo notations and other 
  information written above the staff line. Can specify the style for the renderer
  as `b` for bold, `i` for italic, and `bi` for bold italic. A trailing `!` 
  will elevate the expression from a staff line to the global expression.
  Several markers are automatically elevated, including tempo notes.
  `a tempo`, `grave`, `largo`, `lento`, `adagio`, `larghetto`, `moderato`, `allegretto`, 
  `allegro`, `vivace`, `presto`, and `prestissimo`. Note that cases are kept as is.

- Time signatures, `([INT]/[INT])`; will declare that this and later measures
  will be recorded in the specified time signature. If not declared, 4/4 by default.

For example, this bar:

![Example measure](.github/example.png)

will be written as

```raw
| (4/4) . .. Ky-.. ri-.. e -. E-.. le.. |
```

### Notes

- At present, the parser and visualizer will NOT report any exceptions. Any
  nonsense representations will result in rendering errors.

- The C# implementation of the visualizer calls the parser with an embeddable
  Python distribution, which is not safe for injection attacks.

- Tuplets are NOT supported.