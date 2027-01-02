/* shapes.h - how the operands of an instruction are written, and the directives. */
#ifndef SHAPES_H
#define SHAPES_H

enum {
    I_NONE, I_ALU, I_MOVE, I_COMPARE, I_UNARY, I_SET, I_JUMP, I_THREE_WAY, I_LOOP, I_LOAD, I_STORE, I_LOAD_FIXED,
    I_STORE_FIXED, I_LOAD_UP, I_STORE_UP, I_LOAD_DOWN, I_STORE_DOWN, I_IN, I_OUT, I_TRAP, I_READ_SPECIAL,
    I_WRITE_SPECIAL, I_STACK, I_TEST, I_SWAP, I_PAIR
};

/* The same order as in directives[]. */
enum {
    D_TEXT, D_DATA, D_BSS, D_ORG, D_EQU, D_TRYTE, D_WORD, D_FLOAT, D_TCD, D_ASCIZ, D_PACK, D_SPACE, D_ALIGN, D_TYPE, D_GLOBAL, D_INCLUDE, D_MACRO,
    D_ENDM, D_FUNC, D_ENDFUNC, D_LINE, D_NOTE
};

extern const char *directives[];

#endif
