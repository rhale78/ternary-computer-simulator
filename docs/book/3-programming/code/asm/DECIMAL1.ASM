; DECIMAL1.ASM - decimal sums: each decimal digit takes three trits, so base 27 shows the digits
_start:
        LD    A, [price]                ; 1999
        ADD   A, 0z000501               ; plus 501, digit by digit
        DAA   A                         ; the digits are put right: 2500
        ST    [total], A
        SUB   A, 0z000001
        DAS   A                         ; 2499
        ST    [less], A
        HLT

price:  .tcd 1999
total:  .word 0
less:   .word 0
