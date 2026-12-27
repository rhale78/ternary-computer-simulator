' TABLE.BAS - the multiplication table, in decimal and in balanced ternary.
' New here: a loop inside a loop, and PRINT USING for straight columns.
' Look at the second table: minus times minus is plus, and nothing carries.

PRINT "    x";
FOR column% = 1 TO 10
  PRINT USING "####"; column%;
NEXT
PRINT
PRINT "    --"; STRING$(40, "-")
FOR row% = 1 TO 10
  PRINT USING "  ### "; row%;
  FOR column% = 1 TO 10
    PRINT USING "####"; row% * column%;
  NEXT column%
  PRINT
NEXT row%

PRINT
PRINT "The whole table for one trit:"
FOR a% = -1 TO 1
  FOR b% = -1 TO 1
    PRINT "   "; TRIT$(a%); " x "; TRIT$(b%); " = "; TRIT$(a% * b%);
  NEXT b%
  PRINT
NEXT a%
