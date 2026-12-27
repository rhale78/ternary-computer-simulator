' CHIMES.BAS - a clock tower that strikes the hour.
' New here: PLAY takes a tune as a text. The letters are the notes, a number
' behind one its length (4 is a quarter), O the octave, T the speed, P a pause.
' A tune is a text like any other, so a program can put one together.

DECLARE SUB Tower (hour)
DECLARE SUB Swing (side)

TYPE Bell
  tune AS STRING * 24
  x AS INTEGER
END TYPE

DIM SHARED bells(1 TO 4) AS Bell
FOR i = 1 TO 4
  READ bells(i).tune, bells(i).x
NEXT
DATA O3 E8 G8 >C4, 85, O4 D8 <B8 G4, 109, O3 A8 >C8 E4, 133, O4 D8 <G8 >C2, 157

hour = VAL(LEFT$(TIME$, 2)) MOD 12
IF hour = 0 THEN hour = 12
SCREEN 1
Tower hour
PLAY "T160 MN"
FOR i = 1 TO 4                 ' each bell has a bar of the tune
  LINE (bells(i).x - 9, 60)-STEP(18, 3), RGB(13, 13, -13), BF
  PLAY RTRIM$(bells(i).tune)
  LINE (bells(i).x - 9, 60)-STEP(18, 3), RGB(-8, -8, -4), BF
NEXT
PLAY "P4 T100 O2 L4 ML"
FOR i = 1 TO hour              ' and the deepest one counts the hours
  Swing i MOD 2 * 2 - 1
  PLAY "C"
NEXT
Swing 0
LOCATE 20, 9: PRINT "Press any key to end";
SLEEP

SUB Tower (hour)
  PAINT (0, 0), RGB(-11, -11, -3)
  LINE (75, 55)-(167, 161), RGB(-8, -8, -4), BF
  LINE (75, 54)-(121, 14), RGB(4, -6, -8)
  LINE -(167, 54), RGB(4, -6, -8)
  LINE -(75, 54), RGB(4, -6, -8)
  PAINT (121, 40), RGB(4, -6, -8)
  LINE (95, 100)-(147, 150), RGB(-13, -13, -9), BF
  CIRCLE (121, 82), 13, RGB(11, 11, 7), F
  a = hour * PI / 6
  LINE (121, 82)-STEP(8 * SIN(a), -8 * COS(a)), RGB(-13, -13, -13)
  LINE (121, 82)-(121, 72), RGB(-13, -13, -13)
END SUB

SUB Swing (side)               ' the big bell hangs at (121, 102)
  LINE (96, 101)-(146, 149), RGB(-13, -13, -9), BF
  x = 121 + 6 * side
  LINE (121, 102)-(x, 112), RGB(5, 5, 5)
  CIRCLE (x, 122), 10, RGB(10, 5, -9), F
  LINE (x - 13, 122)-(x + 13, 132), RGB(10, 5, -9), BF
  CIRCLE (x + 4 * side, 136), 3, RGB(2, 0, -8), F
END SUB
