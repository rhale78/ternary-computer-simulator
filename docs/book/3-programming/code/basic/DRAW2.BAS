' DRAW2.BAS - draw a box and a circle, then read the picture back as text
DIM row$(16)
SCREEN 1
red = RGB(13, -13, -13)
LINE (9, 8)-(109, 72), red, B
CIRCLE (59, 40), 28, red
FOR r% = 0 TO 16
  line$ = ""
  FOR c% = 0 TO 55
    IF POINT(c% * 2 + 5, r% * 4 + 8) = red THEN
      line$ = line$ + "#"
    ELSE
      line$ = line$ + "."
    END IF
  NEXT
  row$(r%) = line$
NEXT
SCREEN 0
FOR r% = 0 TO 16
  PRINT row$(r%)
NEXT
