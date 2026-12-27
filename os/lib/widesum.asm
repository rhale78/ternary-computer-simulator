; widesum.asm - sums of numbers with several words (wide.h).
;
; ADC adds the carry of the word before, SBB the borrow, which is a carry of -1. LD, ST and DJNZ leave the flags alone,
; so the carry goes from round to round by itself.

        .text

        .func wide_add                  ; int wide_add(int *r, const int *a, const int *b, int words)
wide_add:
        PUSH  X
        PUSH  Y
        LD    D, [SP+6]                 ; r
        LD    X, [SP+8]                 ; a
        LD    Y, [SP+10]                ; b
        LD    B, [SP+12]
        TST   B                         ; also clears C
.loop:  LD    A, [X]+
        LD    C, [Y]+
        ADC   A, C
        ST    [D]+, A
        DJNZ  B, .loop
        MOV   A, 0
        ADC   A, 0                      ; what is carried out
        POP   Y
        POP   X
        RET
        .endfunc

        .func wide_sub                  ; int wide_sub(int *r, const int *a, const int *b, int words)
wide_sub:
        PUSH  X
        PUSH  Y
        LD    D, [SP+6]
        LD    X, [SP+8]
        LD    Y, [SP+10]
        LD    B, [SP+12]
        TST   B
.loop:  LD    A, [X]+
        LD    C, [Y]+
        SBB   A, C
        ST    [D]+, A
        DJNZ  B, .loop
        MOV   A, 0
        ADC   A, 0
        POP   Y
        POP   X
        RET
        .endfunc
