' COUNT1.BAS - loops and decisions
FOR i = 1 TO 10
  IF i MOD 2 = 0 THEN
    PRINT i; "is even"
  ELSE
    PRINT i; "is odd"
  END IF
NEXT i
total = 0
n = 1
WHILE n <= 100
  total = total + n
  n = n + 1
WEND
PRINT "The sum of 1 to 100 is"; total
