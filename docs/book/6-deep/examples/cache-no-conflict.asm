; Book part 6, chapter 8. Two words 6 trytes apart, read in turn: no conflict (measured: 426 cycles).
_start:  MOV X, 2000
         MOV Y, 2006
         MOV E, 100
loop:    LD B, [X]
         LD C, [Y]
         DJNZ E, loop
         HLT
