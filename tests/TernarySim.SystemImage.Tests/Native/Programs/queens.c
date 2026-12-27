#include <stdio.h>
int row[8], up[15], down[15], place[8], solutions;

void put(int column)
{
    if (column == 8) {
        if (solutions++ == 0) {
            for (int i = 0; i < 8; i++) {
                for (int k = 0; k < 8; k++) {
                    putchar(place[i] == k ? 'Q' : '.');
                }
                putchar('\n');
            }
        }
        return;
    }
    for (int i = 0; i < 8; i++) {
        if (row[i] || up[column + i] || down[column - i + 7]) {
            continue;
        }
        row[i] = up[column + i] = down[column - i + 7] = 1;
        place[column] = i;
        put(column + 1);
        row[i] = up[column + i] = down[column - i + 7] = 0;
    }
}

int main(void)
{
    put(0);
    printf("%d solutions\n", solutions);
    return solutions;
}
