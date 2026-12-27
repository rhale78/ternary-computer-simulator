' GARDEN.BAS - plants that grow by a rule, and a butterfly among them.
' New here: DRAW moves a pen by letters: U up, R right, E up and right, and so
' on; B goes without a line, N comes back. GET keeps a piece of the picture in
' an array and PUT shows it somewhere else, without its black points.

DECLARE SUB Plant (x, height, shade)

DIM shut%(140), wide%(140), behind%(140)       ' room for 17 x 15 points
sky = RGB(-6, 0, 8)
gold$ = STR$(RGB(13, 9, -10))

SCREEN 1
DRAW "C" + gold$ + "BM8,8 E6 D11 H5 BM8,8 H6 D11 E5"
DRAW "BM12,8 P" + gold$ + "," + gold$ + "BM4,8 P" + gold$ + "," + gold$
LINE (8, 4)-(8, 12), RGB(4, -8, -13)
GET (0, 0)-(16, 14), wide%
CLS
DRAW "BM8,8 E3 D6 H3 BM8,8 H3 D6 E3"
LINE (8, 4)-(8, 12), RGB(4, -8, -13)
GET (0, 0)-(16, 14), shut%

LINE (0, 0)-(242, 130), sky, BF
LINE (0, 131)-(242, 161), RGB(-9, -1, -11), BF
CIRCLE (210, 22), 12, RGB(13, 12, 2), F
RANDOMIZE TIMER
FOR i = 0 TO 7
  Plant 18 + i * 29, 6 + INT(RND * 7), RGB(4 + INT(RND * 10), INT(RND * 20) - 10, INT(RND * 20) - 6)
NEXT

x = 5: y = 60
WHILE INKEY$ = "" AND x < 220
  GET (x, y)-(x + 16, y + 14), behind%
  IF beat MOD 2 THEN PUT (x, y), wide%, RGB(-13, -13, -13) ELSE PUT (x, y), shut%, RGB(-13, -13, -13)
  SLEEP 0.08
  PUT (x, y), behind%, PSET
  beat = beat + 1
  x = x + 2: y = 60 + 22 * SIN(x / 17)
WEND
COLOR RGB(13, 13, 13): LOCATE 20, 9: PRINT "Press any key to end";
SLEEP

SUB Plant (x, height, shade)   ' a stem with leaves on both sides and a flower
  PSET (x, 140)
  DRAW "C" + STR$(RGB(-7, 7, -9))
  FOR i = 1 TO height
    DRAW "U7"
    IF i < height THEN
      IF i MOD 2 THEN DRAW "NE5 NR4" ELSE DRAW "NH5 NL4"
    END IF
  NEXT
  DRAW "C" + STR$(shade) + "NU6 ND6 NL6 NR6 NE5 NF5 NG5 NH5"
  CIRCLE STEP(0, 0), 2, RGB(13, 11, -9), F
END SUB
