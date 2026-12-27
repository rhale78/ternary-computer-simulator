; Compares A with B and puts -1, 0 or 1 in D with one three-way branch.
; Change A and B and run: tern run --bare three-way.asm
        MOV   A, 7
        MOV   B, 12
        CMP   A, B
        BR3   less, greater             ; S = -: first label. S = +: second. S = 0: falls through
        MOV   D, 0                      ; equal
        HLT
less:   MOV   D, -1
        HLT
greater: MOV  D, 1
        HLT
