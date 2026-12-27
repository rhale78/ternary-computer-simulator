; Book part 6, chapter 8. Two words 729 trytes apart, read in turn: they use the same cache places (measured: 724 cycles).
_start:  MOV X, 2000
         MOV Y, 2729
         MOV E, 100
loop:    LD B, [X]
         LD C, [Y]
         DJNZ E, loop
         HLT
