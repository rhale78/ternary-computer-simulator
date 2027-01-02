; loader.asm - what stands in front of a program that starts without a system. bootable.c puts the numbers in: each MOV.L and JMP.L
; has its number in the two trytes before the next label. The same instructions are in BootMedia.cs, for "tern bootable".

        .text
        .global copy_part, copy_from, copy_to, copy_count, start_part, start_stack, start_jump
        .func copy_part
copy_part:                              ; only in a ROM: the program goes to its place in the RAM
        MOV.L X, 0
copy_from:
        MOV.L Y, 0
copy_to:
        MOV.L C, 0
copy_count:
.next:  LDT   A, [X]+
        STT   [Y]+, A
        DJNZ  C, .next
start_part:                             ; new code is in memory, so the caches forget what they hold
        MFS   A, CFG
        ADD   A, 6561
        MTS   CFG, A
        MOV   A, 0
        MOV   B, 0
        MOV   C, 0
        MOV   D, 0
        MOV   E, 0
        MOV   X, 0
        MOV   Y, 0
        MOV   FP, 0
        MOV.L SP, 0
start_stack:
        JMP.L copy_part                 ; the distance from the next label on
start_jump:
        .endfunc
