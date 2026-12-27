; tern3.asm - the instructions that only a ternary machine has: the trit by trit tools
_start:
        MOV   A, 0t1T01                 ; 27 - 9 + 1 = 19
        SHL   B, A, 2                   ; B = A * 9: two trits to the left
        SHR   C, A, 1                   ; C = A / 3, rounded to the nearest
        NTI   D, A                      ; every trit: + where it was -, else -
        MOV   E, 0t10T
        AND   E, A                      ; the smaller trit of each pair
        HLT
