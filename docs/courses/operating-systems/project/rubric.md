# Rubric: the operating-systems project

**Kind:** Rubric
**Points:** 18

| What | Not yet (1) | Good (2) | Very good (3) |
|---|---|---|---|
| It works | the new kernel does not start, or the test shows nothing | the test shows the new behaviour on your disk | and the original shows the old, in the same test |
| The change | edits in many places with no pattern; things changed that are not needed | the needed files, small edits | small and clear; each edit is one idea; a comment says why |
| Not broken | other parts fail or were not looked at | `PS`, `MEM`, `COPY` still work | and a larger test (`RACE`, `SPIN`) gives the same kind of result |
| Measurement | none | a number, no method | a number, a method that someone else can repeat, and what the number means |
| The report | parts missing | all parts, short | all parts, and an honest account of what failed on the way |
| Comparison with binary | none | says what is the same | says what is the same and what is different, and whether the difference helps or hurts |
