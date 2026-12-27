int sum(int n)
{
    int total = 0;
    int i;
    for (i = 1; i <= n; i++)
    {
        total = total + i;
    }
    return total;
}

int main(void)
{
    return sum(10);
}
