; A function with the stack: square(A) = A * A, called twice.
        MOV   A, 6
        CALL  square
        MOV   B, A
        MOV   A, -7
        CALL  square
        HLT
square: MUL   A, A
        RET
