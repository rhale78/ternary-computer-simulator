#include <stdio.h>
#include <setjmp.h>
/* A recursive descent parser that leaves through longjmp. */
static const char *p;
static jmp_buf failed;

static int sum(void);

static int factor(void)
{
    int value = 0;
    while (*p == ' ') p++;
    if (*p == '(') {
        p++;
        value = sum();
        if (*p++ != ')') longjmp(failed, 2);
        return value;
    }
    if (*p == '-') { p++; return -factor(); }
    if (*p < '0' || *p > '9') longjmp(failed, 1);
    do { value = value * 10 + *p++ - '0'; } while (*p >= '0' && *p <= '9');
    while (*p == ' ') p++;
    return value;
}

static int product(void)
{
    int value = factor();
    for (;;) {
        int right;
        switch (*p) {
        case '*': p++; value *= factor(); break;
        case '/':
            p++;
            right = factor();
            if (right == 0) longjmp(failed, 3);
            value /= right;
            break;
        default: return value;
        }
    }
}

static int sum(void)
{
    int value = product();
    while (*p == '+' || *p == '-') {
        value += *p++ == '+' ? product() : -product();
    }
    return value;
}

int main(void)
{
    static const char *const lines[] = { "1 + 2 * 3", "(1 + 2) * 3", "-(4 - 10) / 2", "7 / (3 - 3)", "2 * (3", "+", "100 - 1 - 2 - 3" };
    for (int i = 0; i < 7; i++) {
        int problem = setjmp(failed);
        if (problem) {
            printf("%s: problem %d\n", lines[i], problem);
            continue;
        }
        p = lines[i];
        printf("%s = %d\n", lines[i], sum());
    }
    return 0;
}
