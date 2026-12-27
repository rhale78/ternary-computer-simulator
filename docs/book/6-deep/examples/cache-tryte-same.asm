; Book part 6, chapter 8. 200 tryte loads of the same address (measured: 618 cycles).
_start:  MOV X, 2000
         MOV E, 200
loop:    LDT B, [X]
         DJNZ E, loop
         HLT
