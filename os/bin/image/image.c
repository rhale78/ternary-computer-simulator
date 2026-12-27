/* image.c - changes pictures from the prompt and from batch files: IMAGE in.png [out.bmp] [what to do ...] */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <image.h>

enum { DO_GREY, DO_INVERT, DO_BLUR, DO_SHARPEN, DO_EDGES, DO_RIGHT, DO_LEFT, DO_HALF, DO_MIRROR, DO_FLIP, DO_NEAREST, DO_PATTERN,
       DO_SPREAD, DO_SHOW, DO_BRIGHT, DO_CONTRAST, DO_COLORS, DO_SIZE, DO_FIT, DO_CROP };

struct word { const char *name; int numbers; int low; int high; };

static const struct word words[] = {
    { "GREY", 0, 0, 0 }, { "INVERT", 0, 0, 0 }, { "BLUR", 0, 0, 0 }, { "SHARPEN", 0, 0, 0 }, { "EDGES", 0, 0, 0 },
    { "RIGHT", 0, 0, 0 }, { "LEFT", 0, 0, 0 }, { "HALF", 0, 0, 0 }, { "MIRROR", 0, 0, 0 }, { "FLIP", 0, 0, 0 },
    { "NEAREST", 0, 0, 0 }, { "PATTERN", 0, 0, 0 }, { "SPREAD", 0, 0, 0 }, { "SHOW", 0, 0, 0 },
    { "BRIGHT", 1, -26, 26 }, { "CONTRAST", 1, 0, 1000 }, { "COLORS", 1, 1, 27 },
    { "SIZE", 2, 1, IMAGE_SIDE }, { "FIT", 2, 1, IMAGE_SIDE }, { "CROP", 4, 0, IMAGE_SIDE },
};
#define WORDS (sizeof(words) / sizeof(words[0]))

static struct image im;

static int find_word(const char *text)
{
    for (int i = 0; i < WORDS; i++) {
        if (stricmp(text, words[i].name) == 0) {
            return i;
        }
    }
    return -1;
}

/* A whole number between two others. */
static int read_number(const char *text, const struct word *w, int *to)
{
    char *end;
    int value;
    if (text == NULL || strlen(text) > 6) {
        return 0;
    }
    value = strtol(text, &end, 10);
    *to = value;
    return end != text && *end == 0 && value >= w->low && value <= w->high;
}

/* All words are read before anything is done: a mistake at the end shall not cost the time of the beginning. */
static int check(char **argv)
{
    while (*argv) {
        int which = find_word(*argv++);
        const struct word *w;
        if (which < 0) {
            fprintf(stderr, "IMAGE does not know the word %s. IMAGE /? shows them all\n", argv[-1]);
            return 0;
        }
        w = &words[which];
        for (int i = 0; i < w->numbers; i++) {
            int value;
            if (!read_number(*argv, w, &value)) {
                fprintf(stderr, "Behind %s: %d number%s from %d to %d\n", w->name, w->numbers, w->numbers > 1 ? "s" : "", w->low, w->high);
                return 0;
            }
            argv++;
        }
    }
    return 1;
}

static int work(char **argv)
{
    static struct image_colors colors;
    int how = IMAGE_SPREAD;
    int result = 1;
    while (*argv && result == 1) {
        int which = find_word(*argv++);
        int n[4];
        for (int i = 0; i < words[which].numbers; i++) {
            read_number(*argv++, &words[which], &n[i]);
        }
        switch (which) {
        case DO_GREY:     image_grey(&im); break;
        case DO_INVERT:   image_invert(&im); break;
        case DO_BLUR:     result = image_blur(&im); break;
        case DO_SHARPEN:  result = image_sharpen(&im); break;
        case DO_EDGES:    result = image_edges(&im); break;
        case DO_RIGHT:    result = image_turn(&im, IMAGE_RIGHT); break;
        case DO_LEFT:     result = image_turn(&im, IMAGE_LEFT); break;
        case DO_HALF:     result = image_turn(&im, IMAGE_HALF); break;
        case DO_MIRROR:   result = image_turn(&im, IMAGE_MIRROR); break;
        case DO_FLIP:     result = image_turn(&im, IMAGE_FLIP); break;
        case DO_NEAREST:  how = IMAGE_NEAREST; break;
        case DO_PATTERN:  how = IMAGE_PATTERN; break;
        case DO_SPREAD:   how = IMAGE_SPREAD; break;
        case DO_SHOW:     result = image_show(&im); break;
        case DO_BRIGHT:   image_light(&im, n[0], 100); break;
        case DO_CONTRAST: image_light(&im, 0, n[0]); break;
        case DO_COLORS:
            result = image_choose(&colors, &im, n[0]);
            if (result == 1) {
                result = image_reduce(&im, &colors, how);
            }
            break;
        case DO_FIT:
        case DO_SIZE: {
            int width = im.width;
            int height = im.height;
            image_fit(&width, &height, n[0], n[1]);
            result = which == DO_SIZE ? image_resize(&im, n[0], n[1]) : image_resize(&im, width, height);
            break;
        }
        case DO_CROP:     result = image_crop(&im, n[0], n[1], n[2], n[3]); break;
        }
        if (result != 1) {
            fprintf(stderr, "%s: %s\n", words[which].name, which == DO_CROP ? "there is nothing of the picture" : image_error(result));
        }
    }
    return result == 1;
}

int main(int argc, char **argv)
{
    const char *out = NULL;
    char **todo = argv + 2;
    int result;
    if (help_wanted(argc, argv, "IMAGE")) {
        return 0;
    }
    if (argc < 2) {
        fputs("Which picture? IMAGE /? explains it\n", stderr);
        return 2;
    }
    if (argc > 2 && find_word(argv[2]) < 0) {
        const char *kind = path_extension(argv[2]);
        if (stricmp(kind, ".BMP") != 0 && stricmp(kind, ".PIC") != 0) {
            fprintf(stderr, "%s is no word that IMAGE knows and no name of a .BMP or .PIC to write\n", argv[2]);
            return 2;
        }
        out = argv[2];
        todo++;
    }
    if (!check(todo)) {
        return 2;
    }
    result = image_load(&im, argv[1], image_most(), IMAGE_WHITE);
    if (result != 1) {
        fprintf(stderr, "%s: %s\n", argv[1], image_error(result));
        return 1;
    }
    printf("%s: %d x %d pixels", argv[1], im.full_width, im.full_height);
    printf(im.step > 1 ? ", every %d. of them used" : "", im.step);
    puts(im.part ? ", the end is missing" : "");
    if (!work(todo)) {
        return 1;
    }
    if (out) {
        result = image_save(&im, out);
        if (result != 1) {
            fprintf(stderr, "%s: %s\n", out, image_error(result));
            return 1;
        }
        printf("%s: %d x %d pixels\n", out, im.width, im.height);
    }
    image_free(&im);
    return 0;
}
