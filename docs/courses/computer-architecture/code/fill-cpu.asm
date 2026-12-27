; Fills TRYTES trytes of memory with the value 7, one STT at a time.
        .equ TRYTES, 1000

        MOV   X, 20000
        MOV   A, 7
        MOV   C, TRYTES
fill:   STT   [X]+, A
        DJNZ  C, fill
        HLT
