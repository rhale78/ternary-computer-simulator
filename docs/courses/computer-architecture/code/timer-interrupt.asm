; the timer U10 interrupts the processor every 200 cycles; the handler counts the ticks in D.
        .equ IVEC_AT, 2916
        .equ PENDING, 9                 ; interrupt controller: acknowledge by writing + to a trit
        .equ ENABLE, 10
        .equ T_RELOAD, 19
        .equ T_CONTROL, 20

        .org  IVEC_AT - 9 * 10          ; vector -10: line 0, the timer
        JMP   tick

        .org  3100
_start:
        MOV   A, IVEC_AT
        MTS   IVEC, A
        MOV   D, 0
        MOV   A, 200
        OUT   T_RELOAD, A
        MOV   A, 1
        OUT   ENABLE, A                 ; line 0 only
        OUT   T_CONTROL, A              ; run
        EI
spin:   CMP   D, 5
        JLT   spin
        DI
        MFS   B, CYC
        HLT

tick:   ADD   D, D, 1
        MOV   A, 1
        OUT   PENDING, A                ; acknowledge line 0
        RETI
