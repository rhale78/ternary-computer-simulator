; Book part 6, chapter 8. 100 word loads of the same address: one miss, then hits (measured: 318 cycles).
_start:  MOV X, 2000
         MOV E, 100
loop:    LD B, [X]
         DJNZ E, loop
         HLT
