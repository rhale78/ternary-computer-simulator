' TRIT1.BAS - the three-way choice
FOR n = -2 TO 2
  BRANCH n
    NEGATIVE: PRINT n; "is negative; its trits are "; TRIT$(n)
    ZERO: PRINT n; "is zero"
    POSITIVE: PRINT n; "is positive; its trits are "; TRIT$(n)
  END BRANCH
NEXT
PRINT TRIT$(100), TRIT(100, 0), BASE27$(100)
