/* assert.h - stop with a message when something that must be true is not. */
#ifdef NDEBUG
#define assert(condition) ((void)0)
#else
void __assert_failed(const char *what, const char *file, int line);
#define assert(condition) ((condition) ? (void)0 : __assert_failed(#condition, __FILE__, __LINE__))
#endif
