' PANTRY.BAS - what is in the pantry, and what has to be bought.
' New here: TYPE puts values together that belong together. A STRING * 12 always
' has 12 characters and a TRIT is -1, 0 or +1, so every record has the same size
' in the file, and GET and PUT reach record 7 without reading the first six.

TYPE Shelf
  what AS STRING * 12
  count AS INTEGER
  wanted AS INTEGER
  sign AS TRIT                 ' - too few, 0 just right, + more than enough
END TYPE

DECLARE SUB Fill ()
DECLARE SUB Show ()

DIM thing AS Shelf
OPEN "PANTRY.DAT" FOR RANDOM AS #1 LEN = LEN(thing)
IF LOF(1) = 0 THEN Fill

DO
  Show
  PRINT
  INPUT "Number of a thing, or 0 to end: ", n
  IF n < 1 OR n > LOF(1) / LEN(thing) THEN EXIT DO
  GET #1, n, thing
  PRINT "How many of "; RTRIM$(thing.what); " are there now";
  INPUT count
  thing.count = count
  thing.sign = SGN(thing.count - thing.wanted)
  PUT #1, n, thing
LOOP
CLOSE
PRINT "The list is kept in PANTRY.DAT."
END

things:
DATA Flour, 3, 2, Rice, 1, 4, Beans, 6, 6, Honey, 1, 1, Tea, 0, 2, Salt, 2, 1, *, 0, 0

SUB Fill                       ' the first time: from the DATA into the file
  DIM fresh AS Shelf
  RESTORE things
  DO
    READ name$, count, wanted
    IF name$ = "*" THEN EXIT DO
    fresh.what = name$: fresh.count = count: fresh.wanted = wanted
    fresh.sign = SGN(count - wanted)
    PUT #1, , fresh
  LOOP
END SUB

SUB Show
  DIM all(1 TO 50) AS Shelf
  CLS
  PRINT " No  Thing         There  Wanted"
  last = LOF(1) / LEN(all(1))
  FOR i = 1 TO last
    GET #1, i, all(i)
    PRINT USING "###  "; i;
    PRINT all(i).what;
    PRINT USING "  #####  ######   "; all(i).count; all(i).wanted;
    BRANCH all(i).sign
    NEGATIVE
      PRINT "buy"; all(i).wanted - all(i).count
    ZERO
      PRINT
    POSITIVE
      PRINT "enough"
    END BRANCH
  NEXT
END SUB
