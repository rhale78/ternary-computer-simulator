' WORDS.BAS - counts lines, words and letters of a text file.
' New here: OPEN, LINE INPUT # and EOF read a file line by line.
' Try this: print the longest word as well.

DIM letters%(26)
INPUT "Which file (Enter: C:\README.TXT)"; name$
IF name$ = "" THEN name$ = "C:\README.TXT"

OPEN name$ FOR INPUT AS #1
WHILE NOT EOF(1)
  LINE INPUT #1, text$
  lines% = lines% + 1
  text$ = UCASE$(text$)
  inside% = 0
  FOR i% = 1 TO LEN(text$)
    code% = ASC(MID$(text$, i%, 1)) - 64
    IF code% >= 1 AND code% <= 26 THEN
      letters%(code%) = letters%(code%) + 1
      IF inside% = 0 THEN words% = words% + 1: inside% = 1
    ELSE
      inside% = 0
    END IF
  NEXT
WEND
CLOSE #1

PRINT name$; " has"; lines%; "lines and"; words%; "words."
FOR i% = 1 TO 26
  IF letters%(i%) > most% THEN most% = letters%(i%)
NEXT
FOR i% = 1 TO 26
  IF letters%(i%) > 0 THEN
    bar% = letters%(i%) * 20 / most%
    PRINT USING "! ####  "; CHR$(64 + i%); letters%(i%);
    PRINT LEFT$(STRING$(bar%, "*") + SPACE$(20), 24);
    column% = column% + 1
    IF column% MOD 2 = 0 THEN PRINT
  END IF
NEXT
IF column% MOD 2 THEN PRINT
