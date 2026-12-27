; 1000 rounds. The ADD uses the register that the load right in front of it is still reading (load-use).
; CONFIG: 1 PIPE, 3 FWD, 9 BP, 27 ICACHE, 81 DCACHE added up. 121 = all on, 118 = forwarding off.
        .equ CONFIG, 121

        MOV   E, CONFIG
        MTS   CFG, E
        MOV   X, 2000
        MOV   A, 0
        MOV   C, 1000
loop:   LD    B, [X]
        ADD   A, B
        NOP
        DJNZ  C, loop
        HLT
