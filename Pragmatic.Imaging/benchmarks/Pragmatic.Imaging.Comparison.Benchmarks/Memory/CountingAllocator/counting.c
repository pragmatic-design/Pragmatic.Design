// A counting allocator for a whole process, loaded with LD_PRELOAD: every malloc, calloc, realloc, aligned allocation
// and free goes through here to glibc, and while a thread has opened a window (counting_begin) the blocks that thread
// allocates are counted, with the size asked for, until counting_end. A block's size is kept in a table, so a free from
// any thread gives its bytes back and the most held at once is exact, not sampled. Test-only; nothing here ships.
#define _GNU_SOURCE
#include <errno.h>
#include <pthread.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>

extern void *__libc_malloc(size_t size);
extern void *__libc_calloc(size_t count, size_t size);
extern void *__libc_realloc(void *pointer, size_t size);
extern void *__libc_memalign(size_t alignment, size_t size);
extern void __libc_free(void *pointer);

// Open addressing; a window holds far fewer blocks than this, and counting_end reports the run as failed if it fills.
#define SLOTS (1u << 20)
#define TOMBSTONE ((uintptr_t)1)

static uintptr_t keys[SLOTS];
static size_t sizes[SLOTS];
static pthread_mutex_t lock = PTHREAD_MUTEX_INITIALIZER;
static volatile int active;
// Initial-exec: the general TLS model can call malloc on a thread's first access, which would come back here.
static __thread int counting __attribute__((tls_model("initial-exec")));

static long long allocated, blocks, live, peak, overflow;

static size_t slot_of(uintptr_t key) { return (size_t)((key >> 4) * 0x9E3779B97F4A7C15ull) & (SLOTS - 1); }

static void record(void *pointer, size_t size)
{
    if (!counting || pointer == NULL)
        return;
    pthread_mutex_lock(&lock);
    uintptr_t key = (uintptr_t)pointer;
    size_t i = slot_of(key);
    for (size_t probe = 0; probe < SLOTS; probe++, i = (i + 1) & (SLOTS - 1))
    {
        if (keys[i] == 0 || keys[i] == TOMBSTONE)
        {
            keys[i] = key;
            sizes[i] = size;
            allocated += (long long)size;
            blocks++;
            live += (long long)size;
            if (live > peak)
                peak = live;
            pthread_mutex_unlock(&lock);
            return;
        }
    }
    overflow++;
    pthread_mutex_unlock(&lock);
}

static void forget(void *pointer)
{
    if (!active || pointer == NULL)
        return;
    pthread_mutex_lock(&lock);
    uintptr_t key = (uintptr_t)pointer;
    size_t i = slot_of(key);
    for (size_t probe = 0; probe < SLOTS && keys[i] != 0; probe++, i = (i + 1) & (SLOTS - 1))
    {
        if (keys[i] == key)
        {
            keys[i] = TOMBSTONE;
            live -= (long long)sizes[i];
            break;
        }
    }
    pthread_mutex_unlock(&lock);
}

void counting_begin(void)
{
    pthread_mutex_lock(&lock);
    memset(keys, 0, sizeof keys);
    allocated = blocks = live = peak = overflow = 0;
    active = 1;
    pthread_mutex_unlock(&lock);
    counting = 1;
}

// Bytes allocated, blocks allocated, bytes still held, the most held at once; non-zero when the table overflowed.
int counting_end(long long *result)
{
    counting = 0;
    pthread_mutex_lock(&lock);
    active = 0;
    result[0] = allocated;
    result[1] = blocks;
    result[2] = live;
    result[3] = peak;
    int failed = overflow != 0;
    pthread_mutex_unlock(&lock);
    return failed;
}

void *malloc(size_t size)
{
    void *pointer = __libc_malloc(size);
    record(pointer, size);
    return pointer;
}

void *calloc(size_t count, size_t size)
{
    void *pointer = __libc_calloc(count, size);
    record(pointer, count * size);
    return pointer;
}

void *realloc(void *old, size_t size)
{
    void *pointer = __libc_realloc(old, size);
    // A failed realloc leaves the old block where it was, still held.
    if (pointer != NULL || size == 0)
    {
        forget(old);
        record(pointer, size);
    }
    return pointer;
}

void free(void *pointer)
{
    forget(pointer);
    __libc_free(pointer);
}

void *memalign(size_t alignment, size_t size)
{
    void *pointer = __libc_memalign(alignment, size);
    record(pointer, size);
    return pointer;
}

void *aligned_alloc(size_t alignment, size_t size) { return memalign(alignment, size); }

int posix_memalign(void **result, size_t alignment, size_t size)
{
    void *pointer = memalign(alignment, size);
    if (pointer == NULL)
        return ENOMEM;
    *result = pointer;
    return 0;
}
