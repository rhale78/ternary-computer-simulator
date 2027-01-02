/* disasm.c - one T18 instruction at a time. docs/spec/01-isa.md describes the encoding:

       trit    8     7 6 5 4   3 2   1 0
             form   operation  rd    rs          length = 2 + form                */
#include "disasm.h"
#include <stdio.h>
#include <string.h>

/* How the operands are written. */
enum {
    NONE, NUMBER, ENABLE, FROM_SPECIAL, TO_SPECIAL, ALU, COMPARE, UNARY, SETCC, JUMP, BRANCH3, LOOP,
    LOAD, STORE, LOAD_AT, STORE_AT, LOAD_UP, STORE_UP, LOAD_DOWN, STORE_DOWN, INPUT, OUTPUT
};

struct operation {
    char *name;
    char kind;
    char first;                            /* the forms that exist: -1 R, 0 I, 1 L */
    char last;
};

#define LOWEST -33
#define HIGHEST 35
/* From operation -33 to 35. Holes have no name. */
static const struct operation operations[] = {
    { "OUT", OUTPUT, -1, 0 },      { "IN", INPUT, -1, 0 },        { NULL },
    { "STT", STORE_DOWN, -1, -1 }, { "LDT", LOAD_DOWN, -1, -1 },  { "STT", STORE_UP, -1, -1 },
    { "LDT", LOAD_UP, -1, -1 },    { "ST", STORE_DOWN, -1, -1 },  { "LD", LOAD_DOWN, -1, -1 },
    { "ST", STORE_UP, -1, -1 },    { "LD", LOAD_UP, -1, -1 },     { "SWP", LOAD, -1, 1 },
    { "STT", STORE_AT, 1, 1 },     { "LDT", LOAD_AT, 1, 1 },      { "ST", STORE_AT, 1, 1 },
    { "LD", LOAD_AT, 1, 1 },       { "STT", STORE, -1, 1 },       { "LDT", LOAD, -1, 1 },
    { "ST", STORE, -1, 1 },        { "LD", LOAD, -1, 1 },
    { NULL }, { NULL }, { NULL }, { NULL },
    { "DJNZ", LOOP, 0, 1 },        { "BR3", BRANCH3, 1, 1 },      { "RET", JUMP, -1, -1 },
    { "CALL", JUMP, -1, 1 },       { "J", JUMP, -1, 1 },          { NULL },
    { "MTS", TO_SPECIAL, -1, -1 }, { "MFS", FROM_SPECIAL, -1, -1 }, { "EI", ENABLE, -1, -1 },
    { NULL },
    { "NOP", NONE, -1, -1 },       { "HLT", NONE, -1, -1 },       { "INT", NUMBER, 0, 0 },
    { "RETI", NONE, -1, -1 },      { "MOV", ALU, -1, 1 },         { "ADD", ALU, -1, 1 },
    { "SUB", ALU, -1, 1 },         { "ADC", ALU, -1, 1 },         { "SBB", ALU, -1, 1 },
    { "CMP", COMPARE, -1, 1 },     { "NEG", UNARY, -1, -1 },      { "ABS", UNARY, -1, -1 },
    { "SGN", UNARY, -1, -1 },      { "AND", ALU, -1, 1 },         { "OR", ALU, -1, 1 },
    { "XOR", ALU, -1, 1 },         { "MSK", ALU, -1, 1 },         { "SHL", ALU, -1, 0 },
    { "SHR", ALU, -1, 0 },         { "ROL", ALU, -1, 0 },         { "NTI", UNARY, -1, -1 },
    { "PTI", UNARY, -1, -1 },      { "MUL", ALU, -1, 1 },         { "MULH", ALU, -1, 1 },
    { "DIV", ALU, -1, 1 },         { "MOD", ALU, -1, 1 },         { "SET", SETCC, -1, -1 },
    { "CNS", ALU, -1, 1 },         { "DAA", UNARY, -1, -1 },      { "DAS", UNARY, -1, -1 },
    { "DOT", ALU, -1, 1 },         { NULL },
    { "MULW", ALU, -1, -1 },       { NULL },                      { "DIVM", ALU, -1, -1 }
};

/* All indexed from -4 to 4. */
static char *registers[] = { "SP", "FP", "Y", "X", "A", "B", "C", "D", "E" };
static char *conditions[] = { "GE", "NE", "LE", "CC", "", "CS", "LT", "EQ", "GT" };
static char *specials[] = { "SCR1", "SCR0", "CAUSE", "CYC", "FLAGS", "EPC", "EFL", "IVEC", "CFG" };

static void put_base(char *text, char *base, int offset)
{
    if (offset) {
        sprintf(text, "[%s%+d]", base, offset);
    } else {
        sprintf(text, "[%s]", base);
    }
}

static int unknown(char *text, int tryte)
{
    sprintf(text, ".tryte %d", tryte);
    return 1;
}

int disassemble(int address, char *text)
{
    int tryte = *(char *)address;
    int form = tryte >> 8;                 /* shifting rounds to nearest, so this is exactly the top trit */
    int rest = tryte - form * 6561;
    int op = rest >> 4;
    int fields = rest - op * 81;
    int rd = fields >> 2;
    int rs = fields - rd * 9;
    int length = 2 + form;
    int next = address + length;
    int value = form == 0 ? *(char *)(address + 1) : form == 1 ? *(int *)(address + 1) : 0;
    char *d = registers[rd + 4];
    char *s = registers[rs + 4];
    char *condition = conditions[rs + 4];
    char place[27];
    const struct operation *o = &operations[op - LOWEST];
    if (op < LOWEST || op > HIGHEST || o->name == NULL || form < o->first || form > o->last) {
        return unknown(text, tryte);
    }
    put_base(place, s, value);
    switch (o->kind) {
    case NONE:
        strcpy(text, o->name);
        break;
    case NUMBER:
        sprintf(text, "%-5s %d", o->name, value);
        break;
    case ENABLE:
        strcpy(text, rs > 0 ? "EI" : "DI");
        break;
    case FROM_SPECIAL:
        sprintf(text, "%-5s %s, %s", o->name, d, specials[rs + 4]);
        break;
    case TO_SPECIAL:
        sprintf(text, "%-5s %s, %s", o->name, specials[rs + 4], d);
        break;
    case ALU:
        if (form == -1) {
            sprintf(text, "%-5s %s, %s", o->name, d, s);
        } else if (op == 5) {
            sprintf(text, "%-5s %s, %d", o->name, d, value);
        } else {
            sprintf(text, "%-5s %s, %s, %d", o->name, d, s, value);
        }
        break;
    case COMPARE:
        if (form == -1) {
            sprintf(text, "%-5s %s, %s", o->name, d, s);
        } else {
            sprintf(text, "%-5s %s, %d", o->name, s, value);
        }
        break;
    case UNARY:
        sprintf(text, "%-5s %s, %s", o->name, d, s);
        break;
    case SETCC:
        sprintf(text, "SET%-2s %s", condition, d);
        break;
    case JUMP: {
        char name[7];
        sprintf(name, "%s%s", *o->name == 'J' && rs == 0 ? "JMP" : o->name, condition);
        if (op == -7) {
            strcpy(text, name);
        } else if (form == -1) {
            sprintf(text, "%-5s [%s]", name, d);
        } else {
            sprintf(text, "%-5s %d", name, next + value);
        }
        break;
    }
    case BRANCH3:
        sprintf(text, "%-5s %d, %d", o->name, next + *(char *)(address + 1), next + *(char *)(address + 2));
        break;
    case LOOP:
        sprintf(text, "%-5s %s, %d", o->name, d, next + value);
        break;
    case LOAD:
        sprintf(text, "%-5s %s, %s", o->name, d, place);
        break;
    case STORE:
        sprintf(text, "%-5s %s, %s", o->name, place, d);
        break;
    case LOAD_AT:
        sprintf(text, "%-5s %s, [%d]", o->name, d, value);
        break;
    case STORE_AT:
        sprintf(text, "%-5s [%d], %s", o->name, value, d);
        break;
    case LOAD_UP:
        if (rs == -4 && op == -23) {
            sprintf(text, "POP   %s", d);
        } else {
            sprintf(text, "%-5s %s, [%s]+", o->name, d, s);
        }
        break;
    case STORE_UP:
        sprintf(text, "%-5s [%s]+, %s", o->name, s, d);
        break;
    case LOAD_DOWN:
        sprintf(text, "%-5s %s, -[%s]", o->name, d, s);
        break;
    case STORE_DOWN:
        if (rs == -4 && op == -26) {
            sprintf(text, "PUSH  %s", d);
        } else {
            sprintf(text, "%-5s -[%s], %s", o->name, s, d);
        }
        break;
    case INPUT:
        if (form == -1) {
            sprintf(text, "%-5s %s, %s", o->name, d, s);
        } else {
            sprintf(text, "%-5s %s, %d", o->name, d, value);
        }
        break;
    case OUTPUT:
        if (form == -1) {
            sprintf(text, "%-5s %s, %s", o->name, s, d);
        } else {
            sprintf(text, "%-5s %d, %s", o->name, value, d);
        }
        break;
    }
    return length;
}
