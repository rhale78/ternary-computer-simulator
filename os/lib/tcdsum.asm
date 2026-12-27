; tcdsum.asm - the sum of two coded decimal numbers (tcd.h).
;
; ADD treats the digits as numbers of base 27, and DAA or DAS puts them right afterwards. DAA is for two numbers with the
; same sign, whose digits can become too large, and DAS for different signs, where they can turn negative.

        .text

        .func tcd_add                   ; int tcd_add(int a, int b)
tcd_add:
        LD    A, [SP+2]
        LD    B, [SP+4]
        SGN   C, A
        SGN   D, B
        MSK   C, D                      ; the product of the signs: -1 when they differ
        JLT   .differ
        ADD   A, B
        DAA   A
        RET
.differ:
        ADD   A, B
        DAS   A
        RET
        .endfunc
