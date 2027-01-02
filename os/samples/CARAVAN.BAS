' CARAVAN.BAS - lead a caravan through the desert.
' The arrow keys or a gamepad turn it, Esc ends. Everybody you meet (&) joins
' at the end.
' Do not walk into your own people, into a rock (#) or off the map.
' New here: a ring. The places of the caravan are kept in two arrays that have
' no end: behind 242 comes 0. One place is added in front and one is taken away
' behind, and nothing has to be moved.

CONST WIDE = 60, HIGH = 20, RING = 243
DIM px%(RING - 1), py%(RING - 1)
DIM SHARED map$(WIDE + 1, HIGH + 1)
DECLARE SUB Mark (x, y, what$, shade)
DECLARE SUB Scatter (what$, shade)

RANDOMIZE
CLS : LOCATE , , 0
FOR x = 0 TO WIDE + 1: Mark x, 0, ".", 8: Mark x, HIGH + 1, ".", 8: NEXT
FOR y = 1 TO HIGH: Mark 0, y, ".", 8: Mark WIDE + 1, y, ".", 8: NEXT
x = WIDE \ 2: y = HIGH \ 2: dx = 1
length = 3
Scatter "&", 11

DO
  COLOR 0: LOCATE 23, 1: PRINT "Travellers"; length - 3; "   Arrow keys, Esc";
  SLEEP .2 - .001 * length
  key$ = INKEY$
  IF STICK(0) <> 0 THEN key$ = CHR$(0) + CHR$(38 + STICK(0))      ' 37 left, 39 right
  IF STICK(1) <> 0 THEN key$ = CHR$(0) + CHR$(39 + STICK(1))      ' 38 up, 40 down
  SELECT CASE key$
    CASE CHR$(0) + CHR$(37): IF dx = 0 THEN dx = -1: dy = 0
    CASE CHR$(0) + CHR$(39): IF dx = 0 THEN dx = 1: dy = 0
    CASE CHR$(0) + CHR$(38): IF dy = 0 THEN dy = -1: dx = 0
    CASE CHR$(0) + CHR$(40): IF dy = 0 THEN dy = 1: dx = 0
    CASE CHR$(27): EXIT DO
  END SELECT

  IF people = length THEN            ' the last one leaves its place
    last = (head - people + 1 + RING) MOD RING
    Mark px%(last), py%(last), "", 0
  ELSE
    people = people + 1              ' somebody has joined
  END IF
  IF people > 1 THEN Mark x, y, "o", 8

  x = x + dx: y = y + dy
  met$ = map$(x, y)
  IF met$ <> "" AND met$ <> "&" THEN EXIT DO
  head = (head + 1) MOD RING
  px%(head) = x: py%(head) = y
  Mark x, y, "@", 13
  IF met$ = "&" THEN
    SOUND 880, 40
    length = length + 1
    Scatter "&", 11
    IF length MOD 3 = 0 THEN Scatter "#", 0
  END IF
LOOP UNTIL length = RING - 1

COLOR 0: LOCATE 23, 1, 1
PRINT "The caravan has ended with"; length - 3; "travellers.      "

SUB Mark (x, y, what$, shade)        ' on the map and on the screen
  map$(x, y) = what$
  COLOR shade: LOCATE y + 1, x + 1
  IF what$ = "" THEN PRINT " "; ELSE PRINT what$;
END SUB

SUB Scatter (what$, shade)           ' somewhere free
  DO
    x = 1 + INT(RND * WIDE): y = 1 + INT(RND * HIGH)
  LOOP UNTIL map$(x, y) = ""
  Mark x, y, what$, shade
END SUB
