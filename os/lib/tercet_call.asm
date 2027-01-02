; tercet_call.asm - C calls a function value of Tercet.
;
; For C a function is an address. A function value has more: the variables that it has taken along. So C gets the address of one
; of these stubs. Each is only a CALL, and by the address behind that CALL we know which one it was. __t_stub_table says which
; function value belongs to it (struct t_stub in tercet.h). The arguments are pushed once more, with the function value in front.

        .text
        .func __t_stubs
        .macro three
        .align 3
        CALL  __t_stub
        .align 3
        CALL  __t_stub
        .align 3
        CALL  __t_stub
        .endm
        .macro nine
        three
        three
        three
        .endm
        .align 3
__t_stubs:                              ; T_STUBS of them, 3 trytes each
        nine
        nine
        nine
        nine
        nine
        nine
        nine
        nine
        nine

__t_stub:
        POP   A                         ; 2 or 3 behind the beginning of the stub, as long as the CALL is
        SUB   A, __t_stubs+2
        SHR   A, 1                      ; its number
        MUL   A, 6
        ADD   A, __t_stub_table
        PUSH  FP
        MOV   FP, SP
        LD    D, [A+4]                  ; count
        MOV   E, D
        ADD   E, D
        ADD   E, FP
        ADD   E, 2                      ; the last argument: [FP] is the old FP, then comes the way back into C
        TST   D
        JLE   .none
.next:  LD    B, [E]
        PUSH  B
        SUB   E, 2
        DJNZ  D, .next
.none:  LD    B, [A]                    ; the function value
        PUSH  B
        LD    A, [A+2]                  ; the adapter
        CALL  [A]
        MOV   SP, FP
        POP   FP
        RET
        .endfunc

        .bss
        .func __t_stub_table
__t_stub_table:
        .space 486                      ; 6 * T_STUBS
        .endfunc
