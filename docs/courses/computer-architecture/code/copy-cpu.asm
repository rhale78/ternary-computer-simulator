; The same copy with the processor: 1000 trytes from 20000 to 30000, one LDT and one STT each.
        .equ TRYTES, 1000

        MOV   X, 20000
        MOV   Y, 30000
        MOV   A, 7
        MOV   C, TRYTES
fill:   STT   [X]+, A
        DJNZ  C, fill
        MOV   X, 20000
        MOV   C, TRYTES
copy:   LDT   B, [X]+
        STT   [Y]+, B
        DJNZ  C, copy
        MOV   X, 30500
        LDT   D, [X]
        HLT
