/* pick.c - the same decision written twice: with ifs, and with branch (three ways at once) */
int pick_if(int a, int b)
{
    if (a < b) {
        return -1;
    }
    if (a == b) {
        return 0;
    }
    return 1;
}

int pick_branch(int a, int b)
{
    branch (a <=> b) {
        neg:  return -1;
        zero: return 0;
        pos:  return 1;
    }
    return 9;
}
