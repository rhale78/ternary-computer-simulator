' SUBS1.BAS - a SUB and a FUNCTION
FUNCTION Fact(n)
  IF n <= 1 THEN
    Fact = 1
  ELSE
    Fact = n * Fact(n - 1)
  END IF
END FUNCTION

SUB Stars(count)
  PRINT STRING$(count, "*")
END SUB

FOR k = 1 TO 5
  CALL Stars(k)
NEXT
FOR k = 1 TO 6
  PRINT k; "! ="; Fact(k)
NEXT
