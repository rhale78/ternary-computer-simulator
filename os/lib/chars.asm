; chars.asm - getc and putc (stdio.h) while there is something in the buffer, or room. In C they took 50 and 80 cycles for a character.
;
; Everything else - an empty or a full buffer, the end of a line on the screen, a program with several threads - goes to
; __getc_rest and __putc_rest in stdio.c, which find the same arguments. The places in FILE are written out here; stdio.h has the struct:
;   2 buffer   4 size   6 pos   8 end, which is 0 while the file is written   10 writing   11 bylines

        .text

        .func getc                      ; int getc(FILE *f)
getc:
        LD    B, [SP+2]
        LD    C, [B+6]
        LD    D, [B+8]
        LD    E, [__lock]
        CMP   C, D
        JGE   .rest
        TST   E
        JNE   .rest
        LD    A, [B+2]
        ADD   D, C, 1
        ADD   A, C
        ST    [B+6], D
        LDT   A, [A]
        RET
.rest:  JMP   __getc_rest
        .endfunc

        .func fgetc                     ; int fgetc(FILE *f)
fgetc:  JMP   getc
        .endfunc

        .func putc                      ; int putc(int c, FILE *f)
putc:
        LD    B, [SP+4]
        LD    A, [SP+2]
        LDT   C, [B+10]
        LD    E, [__lock]
        TST   C                         ; not yet, or the "file" is a string
        JEQ   .rest
        TST   E
        JNE   .rest
        LDT   D, [B+11]
        LD    C, [B+6]
        TST   D
        JNE   .lines
.put:   LD    E, [B+2]
        LD    D, [B+4]
        ADD   E, C
        ADD   C, C, 1
        CMP   C, D                      ; the last place: then the buffer has to go out
        JGE   .rest
        ST    [B+6], C
        STT   [E], A
        RET
.lines: CMP   D, 1
        JNE   .rest
        CMP   A, '\n'
        JNE   .put
.rest:  JMP   __putc_rest
        .endfunc

        .func fputc                     ; int fputc(int c, FILE *f)
fputc:  JMP   putc
        .endfunc
