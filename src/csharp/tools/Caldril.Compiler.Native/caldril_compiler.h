#ifndef CALDRIL_COMPILER_H
#define CALDRIL_COMPILER_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/* Keep the Native AOT compiler loaded for the life of the process.
 * All functions use the platform C ABI. No input is retained across calls. */
#define CALDRIL_COMPILER_ABI 0x00010000u
typedef enum caldril_compile_status {
    CALDRIL_COMPILED = 0, CALDRIL_INVALID_INPUT, CALDRIL_REFUSED, CALDRIL_COMPILE_LIMIT,
    CALDRIL_COMPILER_ERROR, CALDRIL_COMPILE_CANCELLED, CALDRIL_COMPILE_TIMEOUT,
    CALDRIL_COMPILER_BUSY
} caldril_compile_status;

typedef struct caldril_cancellation caldril_cancellation;
typedef struct caldril_compile_options {
    uint32_t struct_size;
    int32_t level;              /* 2, 3 or 4 */
    int32_t script;             /* 0 links guest.ts.main, 1 runs a top-level script */
    uint32_t timeout_ms;        /* 1..INT32_MAX, including time waiting for the compiler */
    int64_t max_allocated_bytes;/* Total managed allocations during checking and linking */
    caldril_cancellation* cancellation; /* Optional, borrowed until the call returns */
} caldril_compile_options;

#ifdef _WIN32
#define CALDRIL_EXPORT __declspec(dllimport)
#else
#define CALDRIL_EXPORT
#endif

CALDRIL_EXPORT uint32_t caldril_compiler_abi(void);
CALDRIL_EXPORT caldril_compile_status caldril_compiler_warm(void);

/* A cancellation handle may be signalled from any thread. It stays cancelled.
 * Free it once, after every user (including the signalling thread) has returned. */
CALDRIL_EXPORT caldril_cancellation* caldril_cancel_create(void);
CALDRIL_EXPORT caldril_compile_status caldril_cancel_request(caldril_cancellation* handle);
CALDRIL_EXPORT int32_t caldril_cancel_requested(caldril_cancellation* handle);
CALDRIL_EXPORT void caldril_cancel_free(caldril_cancellation* handle);

/* Source and optional host.ts are UTF-8 without a terminating NUL. On success the
 * result is a complete module. A refusal can return UTF-8 diagnostics in its place.
 * Release each non-null result with caldril_compiler_free, including diagnostics. */
CALDRIL_EXPORT caldril_compile_status caldril_compile_utf8(
    const uint8_t* source, size_t length, const uint8_t* bindings, size_t bindings_length,
    const caldril_compile_options* options, uint8_t** output, size_t* size);
CALDRIL_EXPORT void caldril_compiler_free(void* output);

#undef CALDRIL_EXPORT
#ifdef __cplusplus
}
#endif
#endif
