; RELAY.ASM - the function in assembly for RELAY.TCT. The comment with the first line in C is what Tercet reads:
; int sum_in_asm(int *p, int count);
;
; The first argument stands at [SP+2], the next one at [SP+4], and the result goes into A.

        .text
sum_in_asm:
        LD    B, [SP+2]                 ; p
        LD    C, [SP+4]                 ; count
        MOV   A, 0
        CMP   C, 0
        JLE   .done
.next:  LD    D, [B]+                   ; takes a number, and B goes on to the next one
        ADD   A, D
        DJNZ  C, .next
.done:  RET
