; 1000 rounds of a small loop with the switches of the machine set by CONFIG.
; CONFIG is the value written to the special register CFG:
;   1 PIPE, 3 FWD, 9 BP, 27 ICACHE, 81 DCACHE (add up the features that you want on)
; Change the number in the next line and run: tern run --bare config-loop.asm
        .equ CONFIG, 121

        MOV   E, CONFIG
        MTS   CFG, E
        MOV   X, 2000
        MOV   A, 0
        MOV   C, 1000
loop:   LD    B, [X]
        NOP
        ADD   A, B
        DJNZ  C, loop
        HLT
