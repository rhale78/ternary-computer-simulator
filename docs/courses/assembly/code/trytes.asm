; trytes.asm - a word is two trytes, low tryte first
_start:
        MOV   A, 20000
        ST    [word], A                 ; store the whole word
        LDT   B, [word]                 ; the first tryte (the low one)
        LDT   C, [word+1]               ; the second tryte (the high one)
        MUL   C, 19683                  ; a tryte holds 19,683 values: the high one counts that many
        ADD   C, B                      ; low + high * 19683 = the word again
        HLT

word:   .word 0
