; max.asm - the larger of two numbers, with CMP and a jump
_start:
        LD    A, [first]
        LD    B, [second]
        CMP   A, B              ; flags of A - B, nothing else changes
        JGE   done              ; A is at least B: A is the answer
        MOV   A, B
done:
        ST    [biggest], A
        HLT

first:   .word 17
second:  .word 42
biggest: .word 0
