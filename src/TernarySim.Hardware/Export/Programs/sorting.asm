; Check program 2: loops, loads, stores, CALL and RET. Fills an array, sorts it, adds it up and computes 9! by recursion.
        .equ ARRAY, 201             ; an odd address: words need no alignment
        .equ COUNT, 10

_start: MOV   SP, 5000
        MOV   X, ARRAY
        MOV   C, COUNT
        MOV   A, 12345
.fill:  MUL   A, A, 3142
        ADD   A, A, 271
        SHR   B, A, 6
        ST    [X], B
        ADD   X, X, 2
        DJNZ  C, .fill

        CALL  sort

        MOV   X, ARRAY
        MOV   C, COUNT
        MOV   D, 0
.sum:   LD    A, [X]+
        ADD   D, A
        DJNZ  C, .sum
        STA   [100], D

        MOV   A, 9
        CALL  factorial
        STA   [102], A

        MOV   X, ARRAY              ; the signs of the first trytes, one tryte each, backwards
        MOV   Y, 160
        MOV   C, COUNT
.signs: LDT   A, [X]+
        SGN   A, A
        STT   -[Y], A
        DJNZ  C, .signs
        HLT

; Insertion sort. Uses every register.
sort:   PUSH  FP
        MOV   FP, 1
.outer: CMP   FP, COUNT
        JGE   .done
        MOV   X, FP
        ADD   X, FP
        ADD   X, X, ARRAY
        LD    D, [X]
.inner: CMP   X, ARRAY
        JLE   .place
        LD    B, [X-2]
        CMP   B, D
        JLE   .place
        ST    [X], B
        SUB   X, X, 2
        JMP   .inner
.place: ST    [X], D
        ADD   FP, FP, 1
        JMP   .outer
.done:  POP   FP
        RET

factorial:
        CMP   A, 1
        RETLE
        PUSH  A
        SUB   A, A, 1
        CALL  factorial
        POP   B
        MUL   A, B
        RET
