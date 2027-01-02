/* loops.c - the same sum of 400 numbers, written in six ways. What does the compiler do by itself, and what not?   tern cc loops.c */
#include "measure.h"

#define COUNT 400

static int numbers[COUNT];
static int result;

static int get(int i)
{
    return i >= 0 && i < COUNT ? numbers[i] : 0;
}

static void with_a_function(void)
{
    result = 0;
    for (int i = 0; i < COUNT; i++) {
        result += get(i);
    }
}

static void into_memory(void)
{
    result = 0;
    for (int i = 0; i < COUNT; i++) {
        result += numbers[i];
    }
}

static void into_a_local(void)
{
    int sum = 0;
    for (int i = 0; i < COUNT; i++) {
        sum += numbers[i];
    }
    result = sum;
}

static void with_a_pointer(void)
{
    int sum = 0;
    const int *p = numbers;
    for (int n = COUNT; n > 0; n--) {
        sum += *p++;
    }
    result = sum;
}

static void four_at_once(void)
{
    int sum = 0;
    const int *p = numbers;
    for (int n = COUNT / 4; n > 0; n--) {
        sum += p[0];
        sum += p[1];
        sum += p[2];
        sum += p[3];
        p += 4;
    }
    result = sum;
}

static void four_without_waiting(void)
{
    int sum = 0;
    const int *p = numbers;
    for (int n = COUNT / 4; n > 0; n--) {
        int a = *p++;
        int b = *p++;
        int c = *p++;
        int d = *p++;
        sum += a;
        sum += b;
        sum += c;
        sum += d;
    }
    result = sum;
}

int main(void)
{
    for (int i = 0; i < COUNT; i++) {
        numbers[i] = i * 3 - 200;
    }
    printf("The sum of %d numbers                   cycles   each number\n", COUNT);
    MEASURE(with_a_function());
    report("a function for each number", COUNT);
    MEASURE(into_memory());
    report("no function, the sum in a global", COUNT);
    MEASURE(into_a_local());
    report("the sum in a local variable", COUNT);
    MEASURE(with_a_pointer());
    report("a pointer that counts down", COUNT);
    MEASURE(four_at_once());
    report("four in a round", COUNT);
    MEASURE(four_without_waiting());
    report("four in a round, loads first", COUNT);
    printf("the sum is %d\n", result);
    return 0;
}
