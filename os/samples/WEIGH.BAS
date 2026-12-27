' WEIGH.BAS - six weights are enough for everything from 1 to 364 grams.
' The weights are 1, 3, 9, 27, 81 and 243 grams, and they may lie on both pans
' of the balance. Which ones? The trits of the number tell it:
'     +  on the right pan      -  on the left pan, beside the thing      0  not used
' New here: BRANCH goes one of three ways, by the sign of a number.

DO
  INPUT "How many grams (0 ends)"; grams%
  IF grams% <= 0 THEN EXIT DO
  IF grams% > 364 THEN
    PRINT "All six weights together are only 364 grams."
  ELSE
    PRINT grams%; "is "; TRIT$(grams%, 6); " in balanced ternary."
    leftPan$ = "the thing": rightPan$ = ""
    leftSum% = grams%: rightSum% = 0
    weight% = 243
    FOR place% = 5 TO 0 STEP -1
      BRANCH TRIT(grams%, place%)
        NEGATIVE
          leftPan$ = leftPan$ + " +" + STR$(weight%)
          leftSum% = leftSum% + weight%
        ZERO
          ' this weight stays in its box
        POSITIVE
          IF rightPan$ <> "" THEN rightPan$ = rightPan$ + " + "
          rightPan$ = rightPan$ + MID$(STR$(weight%), 2)
          rightSum% = rightSum% + weight%
      END BRANCH
      weight% = weight% \ 3
    NEXT
    PRINT "  left:  "; leftPan$; "  ="; leftSum%
    PRINT "  right: "; rightPan$; "  ="; rightSum%
  END IF
LOOP
PRINT "Good bye."
