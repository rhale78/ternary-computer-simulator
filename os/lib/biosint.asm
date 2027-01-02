; biosint.asm - int __bios(int a, int b, int c, int d): a service of the ROM, see bios.h.

        .text
        .func __bios
__bios: LD    A, [SP+2]
        LD    B, [SP+4]
        LD    C, [SP+6]
        LD    D, [SP+8]
        INT   16
        RET
        .endfunc
