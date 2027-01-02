' MOLES.BAS - a garden with moles in it. Dig everywhere else.
' Arrow keys: move. Space: dig. F: a flag, M for a mole or H for a hole. Esc: end.
' A number says how many moles are in the eight places around it. In the second
' garden there are holes as well, and a hole counts -1. A mole beside a hole is
' 0 then. A dot is different from 0: it means that there is nothing around.

CONST WIDE = 12, HIGH = 9
DIM SHARED thing%(WIDE + 1, HIGH + 1)  ' 1 mole, -1 hole, 0 only earth
DIM SHARED dug%(WIDE + 1, HIGH + 1), flag%(WIDE + 1, HIGH + 1), left, holes
DECLARE SUB Bury (count, what, x, y)
DECLARE SUB Dig (x, y)
DECLARE SUB Show (x, y, cursor)
DECLARE FUNCTION Around (x, y, both)

CLS
PRINT "MOLES"
INPUT "1  a garden with moles     2  moles and holes "; garden
IF garden = 2 THEN holes = 7
RANDOMIZE
CLS : LOCATE , , 0
PRINT "Arrow keys   Space: dig   F: flag   Esc: end"
left = WIDE * HIGH - 14
FOR y = 1 TO HIGH: FOR x = 1 TO WIDE: Show x, y, -1: NEXT: NEXT
x = 6: y = 5

DO
  Show x, y, 1
  LOCATE 14, 1: COLOR 0: PRINT left; "places to dig  ";
  DO: SLEEP .02: key$ = UCASE$(INKEY$): LOOP WHILE key$ = ""
  Show x, y, -1
  SELECT CASE key$
    CASE CHR$(0) + CHR$(37): IF x > 1 THEN x = x - 1
    CASE CHR$(0) + CHR$(39): IF x < WIDE THEN x = x + 1
    CASE CHR$(0) + CHR$(38): IF y > 1 THEN y = y - 1
    CASE CHR$(0) + CHR$(40): IF y < HIGH THEN y = y + 1
    CASE "F": flag%(x, y) = (flag%(x, y) + 2) MOD 3 - 1
    CASE " "
      IF started = 0 THEN            ' the first place is always safe
        Bury 14 - holes, 1, x, y
        Bury holes, -1, x, y
        started = 1
      END IF
      IF thing%(x, y) <> 0 THEN found = thing%(x, y) ELSE Dig x, y
  END SELECT
LOOP UNTIL left = 0 OR found <> 0 OR key$ = CHR$(27)

FOR y = 1 TO HIGH: FOR x = 1 TO WIDE
  IF thing%(x, y) <> 0 THEN dug%(x, y) = 1: Show x, y, -1
NEXT: NEXT
COLOR 0: LOCATE 14, 1, 1
IF left = 0 THEN
  PRINT "The garden is done, and nobody was hurt."
ELSE
  BRANCH found
    NEGATIVE: PRINT "You fell into a hole."
    ZERO: PRINT "The moles stay where they are."
    POSITIVE: PRINT "You have woken a mole."
  END BRANCH
END IF

SUB Bury (count, what, x0, y0)
  FOR i = 1 TO count
    DO
      x = 1 + INT(RND * WIDE): y = 1 + INT(RND * HIGH)
    LOOP UNTIL thing%(x, y) = 0 AND (x <> x0 OR y <> y0)
    thing%(x, y) = what
  NEXT
END SUB

FUNCTION Around (x, y, both)         ' both = 1: how many things, whatever they are
  FOR i = -1 TO 1: FOR j = -1 TO 1
    n = thing%(x + i, y + j)
    IF both = 1 THEN n = ABS(n)
    sum = sum + n
  NEXT: NEXT
  Around = sum
END FUNCTION

SUB Dig (x, y)                       ' where nothing is around, it goes on by itself
  IF x < 1 OR x > WIDE OR y < 1 OR y > HIGH THEN EXIT SUB
  IF dug%(x, y) = 1 THEN EXIT SUB
  dug%(x, y) = 1: left = left - 1
  Show x, y, -1
  IF Around(x, y, 1) = 0 THEN
    FOR i = -1 TO 1: FOR j = -1 TO 1: Dig x + i, y + j: NEXT: NEXT
  END IF
END SUB

SUB Show (x, y, cursor)
  IF dug%(x, y) <> 1 THEN
    COLOR 13, -10
    BRANCH flag%(x, y)
      NEGATIVE: t$ = " H"
      ZERO: t$ = "  "
      POSITIVE: t$ = " M"
    END BRANCH
  ELSEIF thing%(x, y) <> 0 THEN
    COLOR 11, 5
    IF thing%(x, y) = 1 THEN t$ = " M" ELSE t$ = " H"
  ELSEIF Around(x, y, 1) = 0 THEN
    COLOR 0, -13: t$ = " ."
  ELSE
    n = Around(x, y, -1): t$ = STR$(n)
    IF n < 0 THEN COLOR -5, -13 ELSE COLOR 11, -13
  END IF
  LOCATE y + 3, 3 * x + 1
  PRINT t$;
  IF cursor = 1 THEN COLOR -13, 13: PRINT "<"; ELSE PRINT " ";
  COLOR 0, -13
END SUB
