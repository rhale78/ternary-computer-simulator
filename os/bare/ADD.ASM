; Adds two numbers
; Step through it and watch A. HLT with interrupts held off ends the program.
_start:
        LD   A, [first]
        LD   B, [second]
        ADD  A, B
        ST   [sum], A
        HLT

first:  .word 12
second: .word 30
sum:    .word 0
