' DRAW.BAS - a small drawing board.
' Arrow keys move the pen, or hold the left mouse button and draw.
'   C  next colour    F  fill the area right below the pen    E  erase    Q  end
' New here: INKEY$ gives the key that was pressed, or "" when there is none.
' Keys without a character, such as the arrows, give two: CHR$(0) and a number.

DIM shade%(5)
shade%(0) = RGB(13, 13, 13): shade%(1) = RGB(13, -13, -13)
shade%(2) = RGB(-13, 13, -13): shade%(3) = RGB(0, 4, 13)
shade%(4) = RGB(13, 13, -13): shade%(5) = RGB(-13, 13, 13)
SCREEN 1
x% = 121: y% = 81: pressed% = 0
GOSUB frame

DO
  key$ = UCASE$(INKEY$)
  oldx% = x%: oldy% = y%
  SELECT CASE LEN(key$)
    CASE 0: SLEEP 0.01
    CASE 1
      IF key$ = "C" THEN n% = (n% + 1) MOD 6: GOSUB show
      IF key$ = "F" THEN PAINT (x% + 2, y% + 2), shade%(n%)
      IF key$ = "E" THEN GOSUB frame
    CASE 2
      SELECT CASE ASC(MID$(key$, 2))
        CASE 37: x% = x% - 2
        CASE 38: y% = y% - 2
        CASE 39: x% = x% + 2
        CASE 40: y% = y% + 2
      END SELECT
  END SELECT
  mx% = MOUSE(0): my% = MOUSE(1)
  IF MOUSE(2) = 1 THEN
    x% = mx%: y% = my%
    IF pressed% = 0 THEN oldx% = x%: oldy% = y%
    pressed% = 1
  ELSE
    pressed% = 0
  END IF
  IF x% < 1 THEN x% = 1
  IF x% > 241 THEN x% = 241
  IF y% < 11 THEN y% = 11
  IF y% > 160 THEN y% = 160
  IF x% <> oldx% OR y% <> oldy% THEN LINE (oldx%, oldy%)-(x%, y%), shade%(n%)
LOOP UNTIL key$ = "Q" OR key$ = CHR$(27)
END

frame:
  CLS
  LINE (0, 10)-(242, 161), RGB(0, 0, 0), B
show:
  LINE (0, 0)-(7, 7), shade%(n%), BF
  COLOR RGB(5, 5, 5): LOCATE 1, 3
  PRINT "C colour  F fill  E erase  Q quit";
RETURN
