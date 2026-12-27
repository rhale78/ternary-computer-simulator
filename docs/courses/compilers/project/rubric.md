# Rubric: the compilers project

**Kind:** Rubric
**Points:** 18

| What | Not yet (1) | Good (2) | Very good (3) |
|---|---|---|---|
| It works | the new thing does not compile or gives wrong output | the new thing works for the test programs | and for programs that try to break it |
| Old tests | not run | the old tests give the same output with `-R` | with `-S`, `-R`, `-O` and `-B`, all the same |
| The change | edits in many places with no pattern | the needed functions, small edits | each step (scan, parse, check, code) is a clear change, with a comment |
| Measurement | none | a number, no method | a number, a method that can be repeated, and what it means (with the noise of the machine said) |
| The report | parts missing | all parts, short | all parts, and honest about what does not work |
| Comparison with binary | none | says what is the same | says what is the same and what is different, and whether the difference helps or hurts |
