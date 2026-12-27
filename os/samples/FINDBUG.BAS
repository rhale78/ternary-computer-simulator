' FINDBUG.BAS - a program with a mistake, to practise finding one in TB.
' It should print the mean and the middle value of seven weights: 41 and 40.
' The mean is right, but the middle value is not.
'
'   1  Shift+F5 runs it. Look at the output; any key brings you back.
'   2  F2 shows the SUBs and FUNCTIONs. Open Middle, go to the line with
'      "Middle =" and press F9: a breakpoint. Shift+F5 stops there.
'   3  Debug, Add watch: count, and once more: w(3). F6 goes to the immediate
'      window. Type  FOR i = 0 TO 6: PRINT w(i);: NEXT
'      One pair is still in the wrong order. So Sort stops too early.
'   4  In Sort, look at where the two loops end. Put a breakpoint into the
'      inner loop and press F8, step by step: which pair is never compared?
'   5  Repair the line and press Shift+F5.
' The answer stands in the last lines of the main program.

DECLARE SUB Sort (w(), count)
DECLARE FUNCTION Mean (w(), count)
DECLARE FUNCTION Middle (w(), count)

DIM weights(6)
FOR i = 0 TO 6: READ weights(i): NEXT
DATA 52, 47, 44, 40, 38, 35, 31
PRINT "Mean  "; Mean(weights(), 7)
PRINT "Middle"; Middle(weights(), 7)
END
' The answer: the inner loop has to run to last - 1, not to last - 2. The pair
' w(last - 1), w(last) is never compared.

FUNCTION Mean (w(), count)
  FOR i = 0 TO count - 1
    sum = sum + w(i)
  NEXT
  Mean = sum / count
END FUNCTION

FUNCTION Middle (w(), count)
  Sort w(), count
  Middle = w(count \ 2)
END FUNCTION

SUB Sort (w(), count)          ' the largest one rises to the end, again and again
  FOR last = count - 1 TO 1 STEP -1
    FOR i = 0 TO last - 2
      IF w(i) > w(i + 1) THEN SWAP w(i), w(i + 1)
    NEXT
  NEXT
END SUB
