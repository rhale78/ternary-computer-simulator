; SUMW.ASM - int sum_words(int *p, int n): the sum of n words, for a C program
; The arguments are on the stack: the first at [SP+2] (above the return address), the second at [SP+4].
; A function may change A to E. It must give X, Y, FP and SP back as it found them, so X is pushed and popped,
; and after the PUSH the arguments are two trytes further away.
        .text
        .func sum_words
sum_words:
        PUSH  X
        LD    X, [SP+4]                 ; p
        LD    B, [SP+6]                 ; n
        MOV   A, 0
        TST   B
        JLE   .end                      ; nothing to add when n <= 0
.loop:  LD    C, [X]+
        ADD   A, C
        DJNZ  B, .loop
.end:   POP   X
        RET
        .endfunc
