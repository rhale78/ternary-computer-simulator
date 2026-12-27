' ROSES.BAS - flowers made of one formula each.
' New here: SCREEN 2 has 648 x 486 fine points in 27 colours. WINDOW gives them
' coordinates of your own, here -1 to 1 with y going up. VIEW picks a part of
' the screen, and PALETTE says what the colours -13 to 13 look like.

DECLARE SUB Rose (n, d, shade)

SCREEN 2
PALETTE -13, RGB(-13, -12, -9)
FOR i = -12 TO 12              ' a rainbow on the colours -12 to 12
  a = i * PI / 12.5
  PALETTE i, RGB(6 + 7 * COS(a), 6 + 7 * COS(a - 2.1), 6 + 7 * COS(a + 2.1))
NEXT

shade = -12
FOR row = 0 TO 1
  FOR col = 0 TO 2
    VIEW (col * 214 + 6, row * 228 + 6)-(col * 214 + 213, row * 228 + 213), , 13
    WINDOW (-1.1, -1.1)-(1.1, 1.1)
    READ n, d
    Rose n, d, shade
    shade = shade + 4
  NEXT
NEXT
DATA 3, 1, 2, 1, 5, 2, 7, 3, 8, 5, 7, 4

VIEW
LOCATE 59, 2: PRINT "The colours move. Any key ends.";
WHILE INKEY$ = ""              ' nothing is drawn any more, only the colours change
  turn = turn + 1
  FOR i = -12 TO 12
    a = (i + turn) * PI / 12.5
    PALETTE i, RGB(6 + 7 * COS(a), 6 + 7 * COS(a - 2.1), 6 + 7 * COS(a + 2.1))
  NEXT
  SLEEP 0.05
WEND

SUB Rose (n, d, shade)         ' r = cos(n/d * angle), d turns or two times d
  steps = 90 * d
  PSET (1, 0), shade
  FOR i = 1 TO 2 * steps
    a = i * PI / 90
    r = COS(n / d * a)
    x = r * COS(a): y = r * SIN(a)
    IF i > 1 THEN LINE (oldx, oldy)-(x, y), shade + i MOD 4
    oldx = x: oldy = y
  NEXT
END SUB
