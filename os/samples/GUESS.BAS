' GUESS.BAS - the computer thinks of a number, you find it.
' New here: INPUT asks, IF decides, DO ... LOOP repeats.
' Try this: with 1 to 100, seven questions are always enough. Why?

CONST HIGHEST = 100
RANDOMIZE
secret = INT(RND * HIGHEST) + 1

PRINT "I am thinking of a number from 1 to"; HIGHEST
DO
  INPUT "Your guess"; guess
  tries = tries + 1
  IF guess < secret THEN PRINT "Too small."
  IF guess > secret THEN PRINT "Too large."
LOOP UNTIL guess = secret

PRINT "Yes! You needed"; tries; "guesses."
SELECT CASE tries
  CASE 1 TO 4: PRINT "That was lucky."
  CASE 5 TO 7: PRINT "Well done."
  CASE ELSE: PRINT "Try the middle of what is left."
END SELECT
