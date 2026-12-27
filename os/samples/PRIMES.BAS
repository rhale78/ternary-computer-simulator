' PRIMES.BAS - finds prime numbers with the sieve of Eratosthenes.
' New here: DIM makes an array, one name for many numbers.
' Why does the inner loop begin at p% * p%? Smaller multiples are gone already.

CONST LAST% = 2000
DIM crossed%(LAST%)
start = TIMER

FOR p% = 2 TO LAST%
  IF crossed%(p%) = 0 THEN
    count% = count% + 1
    FOR multiple% = p% * p% TO LAST% STEP p%
      crossed%(multiple%) = 1
    NEXT multiple%
  END IF
NEXT p%
seconds = TIMER - start

FOR p% = 2 TO 230
  IF crossed%(p%) = 0 THEN PRINT USING "#####"; p%;
NEXT
PRINT
PRINT "There are"; count%; "primes up to"; LAST%
PRINT USING "That took ##.## seconds."; seconds
