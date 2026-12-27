; 7 / 2 on the math chip U25, then back to a whole number, cut and rounded
        .equ COMMAND, 144
        .equ PA, 145
        .equ PB, 146
        .equ RESULT, 147

        MOV   A, 7
        OUT   PA, A
        MOV   A, 4                      ; whole number to float
        OUT   COMMAND, A
w1:     IN    A, COMMAND
        TST   A
        JGT   w1
        IN    D, RESULT                 ; 7.0

        MOV   A, 2
        OUT   PA, A
        MOV   A, 4
        OUT   COMMAND, A
w2:     IN    A, COMMAND
        TST   A
        JGT   w2
        IN    E, RESULT                 ; 2.0

        OUT   PA, D
        OUT   PB, E
        MOV   A, -3                     ; A / B
        OUT   COMMAND, A
w3:     IN    A, COMMAND
        TST   A
        JGT   w3
        IN    X, RESULT                 ; 3.5, as a float word

        OUT   PA, X
        MOV   A, -4                     ; float to whole number, cut
        OUT   COMMAND, A
w4:     IN    A, COMMAND
        TST   A
        JGT   w4
        IN    B, RESULT                 ; 3

        OUT   PA, X
        MOV   A, -2                     ; the same, rounded
        OUT   COMMAND, A
w5:     IN    A, COMMAND
        TST   A
        JGT   w5
        IN    C, RESULT                 ; 3, not 4: the float of 3.5 is 3.4999...  (a half is not exact in base 3)
        HLT
