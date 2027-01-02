; strings.asm - the functions of string.h that programs use most, apart from those in crt0.asm. In C they took two to five times as long.
;
; None of them reads a tryte behind the end of a text: what comes there may belong to nobody.

        .text

        .func strchr                    ; char *strchr(const char *s, int c)
strchr:
        LD    B, [SP+2]
        LD    C, [SP+4]
.next:  LDT   A, [B]+
        CMP   A, C
        JEQ   .found
        TST   A
        JNE   .next
        RET
.found: SUB   A, B, 1
        RET
        .endfunc

        .func __find                    ; char *__find(const char *s, int value, int count)
__find:                                 ; memchr in string.c, which gives large blocks to the kernel in the end
        LD    B, [SP+2]
        LD    D, [SP+4]
        LD    C, [SP+6]
        CMP   C, 0
        JLE   .none
.next:  LDT   A, [B]+
        CMP   A, D
        JEQ   .found
        DJNZ  C, .next
.none:  MOV   A, 0
        RET
.found: SUB   A, B, 1
        RET
        .endfunc

        .func __differ                  ; int __differ(const char *a, const char *b, int count): memcmp for blocks that are not large
__differ:                               ; words first, and the two trytes of the first word that differs one by one
        LD    B, [SP+2]
        LD    D, [SP+4]
        LD    C, [SP+6]
        CMP   C, 2
        JLT   .rest
.word:  LD    A, [B]+
        LD    E, [D]+
        SUB   C, 2
        CMP   A, E
        JNE   .found
        CMP   C, 2
        JGE   .word
.rest:  CMP   C, 0
        JLE   .same
.byte:  LDT   A, [B]+
        LDT   E, [D]+
        SUB   A, E
        JNE   .out
        DJNZ  C, .byte
.same:  MOV   A, 0
.out:   RET
.found: SUB   B, 2
        SUB   D, 2
        MOV   C, 2
        JMP   .byte
        .endfunc

        .func strncmp                   ; int strncmp(const char *a, const char *b, int count)
strncmp:
        LD    B, [SP+2]
        LD    D, [SP+4]
        LD    C, [SP+6]
        CMP   C, 0
        JLE   .same
.next:  LDT   A, [B]+
        LDT   E, [D]+
        TST   A
        JEQ   .last
        SUB   A, E
        JNE   .out
        DJNZ  C, .next
.same:  MOV   A, 0
.out:   RET
.last:  SUB   A, E
        RET
        .endfunc

        .func stricmp                   ; int stricmp(const char *a, const char *b)
stricmp:
        LD    B, [SP+2]
        LD    D, [SP+4]
        MOV   C, 193710244
        JMP   __fold
        .endfunc

        .func strnicmp                  ; int strnicmp(const char *a, const char *b, int count)
strnicmp:
        LD    B, [SP+2]
        LD    D, [SP+4]
        LD    C, [SP+6]
        JMP   __fold
        .endfunc

; Two letters that differ are made large before they are compared. Up to 127 that is done here, toupper of ctype.h does it for the others.

        .func __fold                    ; the texts in B and D, the count in C
__fold:
        CMP   C, 0
        JLE   .same
.next:  LDT   A, [B]+
        LDT   E, [D]+
        CMP   A, E
        JNE   .look
        TST   A
        JEQ   .out
.goes:  DJNZ  C, .next
.same:  MOV   A, 0
.out:   RET
.look:  CMP   A, 127
        JGT   .rare
        CMP   E, 127
        JGT   .rare
        CMP   A, 'a'
        JLT   .a
        CMP   A, 'z'
        JGT   .a
        SUB   A, 32
.a:     CMP   E, 'a'
        JLT   .b
        CMP   E, 'z'
        JGT   .b
        SUB   E, 32
.b:     SUB   A, E
        JEQ   .goes
        RET
.rare:  PUSH  B
        PUSH  C
        PUSH  D
        PUSH  E
        PUSH  A
        CALL  toupper
        POP   B
        POP   E
        PUSH  A
        PUSH  E
        CALL  toupper
        POP   B
        POP   E
        SUB   E, A
        MOV   A, E
        POP   D
        POP   C
        POP   B
        TST   A
        JEQ   .goes
        RET
        .endfunc
