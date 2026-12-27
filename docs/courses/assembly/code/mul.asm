; mul.asm - what does one instruction cost? The cycle counter CYC is read before and after.
; C: reading the counter twice (the base line). D: MUL. E: SHL. Y: DIV. Take C away from the others.
_start:
        MOV   B, 63
        MFS   A, CYC
        MFS   C, CYC
        SUB   C, A                      ; the base line

        MFS   A, CYC
        MUL   X, B, 9                   ; multiply by 9
        MFS   D, CYC
        SUB   D, A

        MFS   A, CYC
        SHL   X, B, 2                   ; shift two trits left: times 9, too
        MFS   E, CYC
        SUB   E, A

        MFS   A, CYC
        DIV   X, B, 9                   ; divide by 9
        MFS   Y, CYC
        SUB   Y, A
        HLT
