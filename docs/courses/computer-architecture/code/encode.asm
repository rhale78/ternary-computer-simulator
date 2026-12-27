; One instruction of each form. Run: tern asm encode.asm -o encode.exe, then tern dis encode.exe
        ADD   A, B, 42          ; form I: two trytes
        SUB   A, B              ; form R: one tryte
        MOV   A, 100000         ; form L: three trytes
        LD    C, [X+4]
        JLT   there
        NOP
there:  HLT
