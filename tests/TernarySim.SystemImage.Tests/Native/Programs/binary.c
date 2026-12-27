/* binary.h, whose SHA-256 is assembly with macros of its own. */
#include <stdio.h>
#include <string.h>
#include <binary.h>
#include <wide.h>

int main(void)
{
    struct binsha s;
    struct bincode c;
    char digest[32];
    char text[80];
    int crc[2] = { 0, 0 };
    int r[3];
    int e;
    float f;
    static const char third[8] = { 0x3F, 0xD5, 0x55, 0x55, 0x55, 0x55, 0x55, 0x55 };
    bin_sha256_start(&s);
    bin_sha256(&s, "abc", 3);
    bin_sha256_end(&s, digest);
    bin_code_start(&c, CODE_HEX);
    text[bin_code(&c, text, digest, 32)] = 0;
    printf("%s\n", text);
    bin_crc32(crc, "123456789", 9);
    printf("%04x%04x\n", crc[1], crc[0]);
    bin_read_real(&f, third, 8, BIN_BIG);
    bin_read_digits(r, 2, &e, third, 8, BIN_BIG, 10);
    printf("%.5f %se%d\n", f, wide_text(text, r, 2), e);
    return bin_write(text, -2, 4, BIN_SIGNED + BIN_BIG) * text[3];
}
