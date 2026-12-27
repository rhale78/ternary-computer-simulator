' SINE.BAS - draws the sine and the cosine.
' New here: SCREEN 1 has 243 x 162 points, (0, 0) is the upper left one.
' Try this: replace SIN(x) by SIN(x) + SIN(3 * x) / 3.

CONST MIDDLE = 80, HEIGHT = 60
SCREEN 1
grey% = RGB(-6, -6, -6)

' The axes, with a mark at every quarter turn
LINE (0, MIDDLE)-(242, MIDDLE), grey%
FOR quarter% = 0 TO 4
  x% = quarter% * 60
  LINE (x%, MIDDLE - 3)-(x%, MIDDLE + 3), grey%
NEXT

' 240 points are one full turn, that is 2 * PI
FOR x% = 0 TO 242
  angle = x% / 240 * 2 * PI
  PSET (x%, MIDDLE - HEIGHT * SIN(angle)), RGB(13, 13, -13)
  PSET (x%, MIDDLE - HEIGHT * COS(angle)), RGB(-13, 13, 13)
NEXT

COLOR RGB(13, 13, -13): LOCATE 1, 14: PRINT "sine";
COLOR RGB(-13, 13, 13): LOCATE 1, 34: PRINT "cosine";
COLOR RGB(13, 13, 13): LOCATE 20, 1: PRINT "Press a key";
SLEEP
