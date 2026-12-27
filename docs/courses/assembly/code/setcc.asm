; setcc.asm - a comparison as a number: SETLT puts 1 into A when the last compare said "less", else 0
_start:
        MOV   B, 3
        CMP   B, 8
        SETLT A                         ; 3 < 8: A = 1
        CMP   B, 3
        SETLT C                         ; 3 < 3 is false: C = 0
        HLT
