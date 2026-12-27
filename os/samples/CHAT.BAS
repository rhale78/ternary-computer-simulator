' CHAT.BAS - writes to another computer over the serial cable, and shows what
' it answers. Run it on both. With a loopback plug you talk to yourself.
' New here: OPEN "COM1:", LOC, and PLAY "MB", a bell that nobody waits for.
' Try this: send the time with each line, or a tune that the other side PLAYs.

ON ERROR GOTO trouble
OPEN "COM1:" FOR RANDOM AS #1          ' "COM1:9600,N,8,1" would be slower
PRINT "Type a line and press Enter. Esc ends the talk."
PLAY "MB T200 L16 O4"

DO
  k$ = INKEY$
  SELECT CASE k$
  CASE ""
    IF LOC(1) = 0 THEN SLEEP 0.02      ' nothing to do: let others work
  CASE CHR$(27)
    EXIT DO
  CASE CHR$(13), CHR$(10)
    PRINT #1, mine$                    ' the whole line goes out at once
    PRINT : mine$ = ""
  CASE CHR$(8)
    IF LEN(mine$) THEN mine$ = LEFT$(mine$, LEN(mine$) - 1): PRINT k$; " "; k$;
  CASE ELSE
    IF LEN(k$) = 1 THEN mine$ = mine$ + k$: PRINT k$;
  END SELECT
  IF LOC(1) > 0 THEN
    LINE INPUT #1, theirs$             ' waits for the rest of the line
    PRINT : PRINT "   > "; theirs$
    PRINT mine$;
    PLAY "E >C"
    PLAY "<"
  END IF
LOOP
PRINT
END

trouble:
  IF ERR <> 68 THEN ON ERROR GOTO 0    ' show what it is, and end
  PRINT "Another program has the serial port. Try again later."
  END
