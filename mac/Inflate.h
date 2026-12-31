#pragma once
#include <zlib.h>

// Windows stores a single raw DEFLATE record per frame (no zlib header).
static inline int kalton_decode(const void *input, unsigned length, void *result, unsigned size) {
    z_stream state = {0};
    if (inflateInit2(&state, -MAX_WBITS) != Z_OK) return 0;
    state.next_in = (Bytef *)input;
    state.avail_in = length;
    state.next_out = result;
    state.avail_out = size;
    int ok = inflate(&state, Z_FINISH) == Z_STREAM_END &&
             state.total_out == size && state.total_in == length;
    inflateEnd(&state);
    return ok;
}
