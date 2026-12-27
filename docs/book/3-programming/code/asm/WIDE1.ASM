; WIDE1.ASM - adding two numbers of two words (36 trits) with ADD and ADC
; a = 100000000 + 5 * 3^18 ,  b = 150000000 + 7 * 3^18
_start:
        LD    A, [a_low]
        LD    B, [a_high]
        LD    C, [b_low]
        LD    D, [b_high]
        ADD   A, C                      ; the low words: the carry goes into C of the flags
        ADC   B, D                      ; the high words and the carry
        ST    [sum_low], A
        ST    [sum_high], B
        HLT

a_low:  .word 100000000
a_high: .word 5
b_low:  .word 150000000
b_high: .word 7
sum_low:  .word 0
sum_high: .word 0
