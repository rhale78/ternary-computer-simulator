' ARR1.BAS - an array, sorted by bubbles
DIM a%(7)
DATA 42, 7, 19, 3, 88, 25, 61, 1
FOR i% = 0 TO 7
  READ a%(i%)
NEXT
FOR pass% = 0 TO 6
  FOR i% = 0 TO 6 - pass%
    IF a%(i%) > a%(i% + 1) THEN SWAP a%(i%), a%(i% + 1)
  NEXT
NEXT
FOR i% = 0 TO 7
  PRINT a%(i%);
NEXT
PRINT
