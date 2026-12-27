' HANOI.BAS - the towers of Hanoi.
' Move the tower from A to C, one disk at a time, never a large disk on a
' small one. New here: a SUB that calls itself. To move four disks, move three
' out of the way, move the largest one, and move the three on top of it.

DIM SHARED moves%, height%(3)

INPUT "How many disks (1 to 8)"; disks%
IF disks% < 1 OR disks% > 8 THEN PRINT "Please 1 to 8.": END
height%(1) = disks%

Move disks%, 1, 3, 2
PRINT moves%; "moves; 2 ^ disks - 1 is"; 2 ^ disks% - 1

SUB Move (count%, from%, onto%, other%)
  IF count% = 0 THEN EXIT SUB
  Move count% - 1, from%, other%, onto%
  moves% = moves% + 1
  height%(from%) = height%(from%) - 1
  height%(onto%) = height%(onto%) + 1
  IF moves% <= 31 THEN
    PRINT USING "###. disk # from ! to !   "; moves%; count%; Peg$(from%); Peg$(onto%);
    PRINT height%(1); height%(2); height%(3)
  END IF
  Move count% - 1, other%, onto%, from%
END SUB

FUNCTION Peg$ (number%)
  Peg$ = CHR$(64 + number%)
END FUNCTION
