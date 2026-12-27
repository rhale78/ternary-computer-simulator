/* ATTRIB - shows or changes the attributes of files.   ATTRIB [+R] [-R] [+H] [-H] [+S] [-S] [name ...] [/R]
   An attribute is one trit of a tryte. So is what to do with it: 1 sets it, T takes it away, 0 leaves it. */
#include <stdio.h>
#include <string.h>
#include <ctype.h>
#include <tools.h>

static int change;                         /* one trit for each of the three, at the places they have in a file */
static int failed;

static int one(const char *path, struct dirent *entry)
{
    int result;
    int now = entry->attr;
    if (change == 0) {
        printf("%c%c%c  %s\n", __trit(now, 1) == 1 ? 'R' : '-', __trit(now, 2) == 1 ? 'H' : '-',
               __trit(now, 3) == 1 ? 'S' : '-', path);
        return 0;
    }
    /* What is asked for decides; where nothing is asked, the old trit stays. */
    now = 0;
    for (int i = 1; i <= 3; i++) {
        trit t = __trit(change, i) ? __trit(change, i) : __trit(entry->attr, i);
        now += (t == 1) << i;
    }
    result = dos_setattr(path, now);
    if (result < 0) {
        tool_error(path, result);
        failed = 1;
    }
    return 0;
}

/* +R, -H ... Returns 0 when the word is something else. */
static int take_change(const char *word)
{
    int place;
    if (word[0] != '+' && word[0] != '-' || word[1] == 0 || word[2]) {
        return 0;
    }
    switch (toupper(word[1])) {
    case 'R': place = ATTR_READONLY; break;
    case 'H': place = ATTR_HIDDEN; break;
    case 'S': place = ATTR_SYSTEM; break;
    default:  return 0;
    }
    change -= change @ place;              /* the last word counts */
    change += word[0] == '+' ? place : -place;
    return 1;
}

int main(int argc, char **argv)
{
    int named = 0;
    if (help_wanted(argc, argv, "ATTRIB")) {
        return 0;
    }
    if (tool_switches(argc, argv, "R", "ATTRIB") < 0) {
        return 2;
    }
    for (int i = 1; i < argc; i++) {
        if (argv[i] && take_change(argv[i])) {
            argv[i] = NULL;
        } else if (argv[i]) {
            named++;
        }
    }
    if (change && !named) {
        fprintf(stderr, "ATTRIB needs the name of a file to change. Try HELP ATTRIB\n");
        return 2;
    }
    if (!named) {
        argv[0] = "*";
        named = 1;
    } else {
        argv[0] = NULL;
    }
    for (int i = 0; i < argc; i++) {
        struct dirent entry;
        int found;
        if (argv[i] == NULL) {
            continue;
        }
        if (!tool_has('R') && !path_haswild(argv[i]) && *argv[i] && dos_stat(argv[i], &entry) >= 0) {
            one(argv[i], &entry);          /* a folder has attributes, too */
            continue;
        }
        found = tool_walk(argv[i], tool_has('R'), one);
        if (found <= 0) {
            tool_error(argv[i], found ? found : E_NOTFOUND);
            failed = 1;
        }
    }
    return failed;
}
