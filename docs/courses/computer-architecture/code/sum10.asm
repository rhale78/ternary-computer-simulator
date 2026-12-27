; Adds 1 + 2 + ... + 10 into A. Run: tern run --bare sum10.asm --trace
        MOV   A, 0
        MOV   C, 10
again:  ADD   A, C
        DJNZ  C, again
        HLT
