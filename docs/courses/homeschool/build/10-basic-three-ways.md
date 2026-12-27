# Unit 10: BASIC for builders, 2: three ways

**Level:** School (11 to 14).
**Time:** about 50 minutes, then 20 minutes for the worksheet.
**You need:** unit 9.
**You will have:** a teenager who writes a function and uses the three-way decision `BRANCH`, which fits a three-valued machine.

```mermaid
flowchart TD
    N[n] --> B{BRANCH n}
    B -- NEGATIVE --> Neg[below zero]
    B -- ZERO --> Z[zero]
    B -- POSITIVE --> P[above zero]
```

*Figure 1: A number has one of three signs. `BRANCH` has one way for each.*

## The aim

Most languages decide with `IF`, which has two ways. The machine's own compare gives three: less, equal, greater. BASIC on this machine has a statement for it. Your teenager uses it, and also meets a **function**: a named piece of program that gives back an answer.

## What to say and do

**1.** Open `TB THREE.BAS` and type this program:

```basic
' THREE.BAS - a function with three ways
FUNCTION Word$ (n)
  BRANCH n
    NEGATIVE: Word$ = "below zero"
    ZERO: Word$ = "zero"
    POSITIVE: Word$ = "above zero"
  END BRANCH
END FUNCTION

FOR n = -4 TO 4 STEP 2
  PRINT n; "is "; Word$(n)
NEXT n
```

**2.** Run it with **Shift+F5**. It prints:

```text
-4 is below zero
-2 is below zero
 0 is zero
 2 is above zero
 4 is above zero
```

3. Ask: "What does `Word$ = ...` do?" In a function, you give back the answer by assigning it to the function's own name.
4. Compare with `IF`. Write the same with `IF n < 0 THEN ... ELSEIF n = 0 THEN ... ELSE ...`. It works, but an `IF` chain needs up to two comparisons, while `BRANCH` looks at the sign. On the processor the sign is one trit, and one instruction (`BR3`, see [unit 14](14-one-instruction-at-a-time.md)) jumps three ways.
5. Change `STEP 2` to `STEP 1`. What is printed for 0? Where was `ZERO` used?
6. **Try to break it.** Remove the line with `ZERO:` and run it. The machine prints `0 is` and nothing after it: no way gave the function a value, so it answers with an empty text. No message warns you. That is why every way must set the answer.

> **Compare with binary.** A binary computer decides with two ways, and a three-way choice needs two decisions one after the other. With three values in a trit, one decision can have three results. This is a real saving in instructions, and one place where ternary is simply nicer. It is a small thing: most programs have few three-way decisions.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| `Word$` never gets a value | The assignment is missing in one way | Check that each way sets it |
| A message about the function | A function must be written as `FUNCTION name (parameter)` and end with `END FUNCTION` | Compare with the example |
| The `STEP` is forgotten | The loop runs by 1 | Add `STEP 2` |

## How to see that it was understood

Ask: "Write a function that gives `'cold'`, `'mild'` or `'hot'` for a temperature below 10, from 10 to 25, and above 25." They need two comparisons, not `BRANCH` (because `BRANCH` has only the sign): a good moment to say what `BRANCH` can and cannot do.

**Next:** [worksheet 10](10-basic-three-ways-worksheet.md), then [unit 11](11-basic-an-adder.md).
