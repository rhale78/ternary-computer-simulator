; count.asm - how many times does the loop run? DJNZ counts B down and jumps while B is not 0
_start:
        MOV   B, 5
        MOV   A, 0
loop:
        ADD   A, 10
        DJNZ  B, loop
        HLT
