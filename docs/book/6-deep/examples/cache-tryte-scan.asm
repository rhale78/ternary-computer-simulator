; Book part 6, chapter 8. 200 tryte loads walking over memory (stride 1): one miss in three (measured: 684 cycles).
_start:  MOV X, 2000
         MOV E, 200
loop:    LDT B, [X]+
         DJNZ E, loop
         HLT
