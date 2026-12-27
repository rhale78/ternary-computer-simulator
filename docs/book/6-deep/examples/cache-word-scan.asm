; Book part 6, chapter 8. 100 word loads walking over memory (stride 2): every load misses the data cache.
; Compare the cycle count with cache-word-same.asm (measured: 418 against 318).
_start:  MOV X, 2000
         MOV E, 100
loop:    LD B, [X]+
         DJNZ E, loop
         HLT
