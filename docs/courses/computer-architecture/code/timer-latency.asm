; Starts the timer and reads the cycle counter at that moment (B); the handler reads it again (E).
; E - B is about RELOAD plus a constant: the time from the start order to the handler's first instruction.
        .equ RELOAD, 200
        .equ IVEC_AT, 2916
        .equ ENABLE, 10
        .equ T_RELOAD, 19
        .equ T_CONTROL, 20

        .org  IVEC_AT - 9 * 10          ; vector -10: the timer
        JMP   tick

        .org  3100
_start: MOV   A, IVEC_AT
        MTS   IVEC, A
        MOV   A, RELOAD
        OUT   T_RELOAD, A
        MOV   A, 1
        OUT   ENABLE, A
        EI
        MFS   B, CYC
        OUT   T_CONTROL, A              ; start
spin:   NOP
        JMP   spin

tick:   MFS   E, CYC
        SUB   E, B
        HLT
