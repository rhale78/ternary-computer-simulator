' TILES.BAS - eight tiles and one gap. Bring them into order.
' The arrow keys push a tile into the gap, Esc gives up.
' New here: one array is the whole game. To shuffle, the program makes 243
' moves of its own. If it just threw the tiles down, every second puzzle would
' have no solution. Why? (Count how many tiles stand before a smaller one.)

DECLARE SUB Push (code)
DECLARE SUB Show ()
DECLARE FUNCTION Ordered ()
DIM SHARED tile%(8), gap, moves

RANDOMIZE
FOR i = 0 TO 7: tile%(i) = i + 1: NEXT
gap = 8
FOR i = 1 TO 243: Push 37 + INT(RND * 4): NEXT
IF Ordered = 1 THEN Push 40
moves = 0

CLS : LOCATE , , 0
PRINT "TILES     Arrow keys push a tile, Esc gives up"
DO
  Show
  DO: SLEEP .02: key$ = INKEY$: LOOP WHILE key$ = ""
  IF LEN(key$) = 2 THEN Push ASC(RIGHT$(key$, 1))
LOOP UNTIL Ordered = 1 OR key$ = CHR$(27)
Show
LOCATE 18, 1, 1
IF Ordered = 1 THEN PRINT "In order, after"; moves; "moves." ELSE PRINT "Until next time."

' The code of an arrow key says where the tile goes: 37 left, 38 up, 39 right, 40 down.
SUB Push (code)
  from = gap
  SELECT CASE code
    CASE 37: IF gap MOD 3 < 2 THEN from = gap + 1
    CASE 38: IF gap < 6 THEN from = gap + 3
    CASE 39: IF gap MOD 3 > 0 THEN from = gap - 1
    CASE 40: IF gap > 2 THEN from = gap - 3
  END SELECT
  IF from <> gap THEN
    SWAP tile%(from), tile%(gap)
    gap = from: moves = moves + 1
  END IF
END SUB

FUNCTION Ordered
  Ordered = 1
  FOR i = 0 TO 7
    IF tile%(i) <> i + 1 THEN Ordered = -1
  NEXT
END FUNCTION

SUB Show
  FOR i = 0 TO 8
    row = 4 + 4 * (i \ 3): column = 6 + 8 * (i MOD 3)
    n = tile%(i)
    IF n = 0 THEN COLOR -13, -13 ELSE IF n = i + 1 THEN COLOR -13, -7 ELSE COLOR -13, 11
    LOCATE row, column: PRINT "       ";
    LOCATE row + 1, column: PRINT "  "; STR$(n); "   ";
    LOCATE row + 2, column: PRINT "       ";
  NEXT
  COLOR 0, -13
  LOCATE 16, 6: PRINT "Moves"; moves; "  ";
END SUB
