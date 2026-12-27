; wide.asm - add two numbers of two words (36 trits): ADD for the low words, ADC for the high ones
_start:
        LD    A, [a_low]
        LD    B, [a_high]
        LD    C, [b_low]
        LD    D, [b_high]
        ADD   A, C                      ; the carry goes into the flag C
        ADC   B, D                      ; the high words and the carry
        ST    [sum_low], A
        ST    [sum_high], B
        HLT

a_low:    .word 100000000
a_high:   .word 5
b_low:    .word 150000000
b_high:   .word 7
sum_low:  .word 0
sum_high: .word 0
