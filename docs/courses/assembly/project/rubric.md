# Rubric: the assembly project

**Kind:** Rubric
**Points:** 18

| What | Not yet (1) | Good (2) | Very good (3) |
|---|---|---|---|
| It works | does not show the right thing on the screen | shows the right thing bare or from a disk | shows the right thing both ways, and for the whole run |
| The timer and the handler | busy loop, or the handler does not clear its line | handler saves what it changes, clears the line, returns | and the handler is short; the main loop sleeps with `HLT` |
| The screen | writes outside the screen or leaves old text | clears first, writes in the right places | clears, uses colours well, and a number is written in decimal digits correctly |
| The code | no comments, jumps without names | comments and names for the main parts | and a table or a function that avoids repeating |
| The report | missing parts | all parts, short | all parts, and the memory map agrees with `tern dis` |
| The comparison with binary | none | says what is the same | says what is the same, what is different, and for the different, whether it helps or hurts |
