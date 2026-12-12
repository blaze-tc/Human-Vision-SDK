#pragma once
#include <cstddef>
#include <cstdint>
#include <cstring>
#if defined(__aarch64__)
#include <arm_neon.h>
#elif defined(__SSE2__) || (defined(_M_X64) && !defined(_M_ARM64EC))
#include <emmintrin.h>
#endif

namespace humanvision::runtime {
// Check the entire tensor, including background anchors. Integer exponent
// tests keep NaN rejection independent of floating-point control settings.
// NEON and SSE2 check four values at once. Tails stay inside the input.
inline bool AllFinite(const float* values, size_t count) noexcept {
    if (!values) return count == 0;
    size_t i = 0;
#if defined(__aarch64__)
    const auto exponent = vdupq_n_u32(0x7f800000u);
    for (; i + 4 <= count; i += 4) {
        const auto bits = vreinterpretq_u32_f32(vld1q_f32(values + i));
        if (vmaxvq_u32(vceqq_u32(vandq_u32(bits, exponent), exponent))) return false;
    }
#elif defined(__SSE2__) || (defined(_M_X64) && !defined(_M_ARM64EC))
    const auto exponent = _mm_set1_epi32(0x7f800000);
    for (; count - i >= 4; i += 4) {
        const auto bits = _mm_castps_si128(_mm_loadu_ps(values + i));
        const auto invalid = _mm_cmpeq_epi32(_mm_and_si128(bits, exponent), exponent);
        if (_mm_movemask_epi8(invalid)) return false;
    }
#endif
    for (; i < count; ++i) {
        uint32_t bits; std::memcpy(&bits, values + i, sizeof(bits));
        if ((bits & 0x7f800000u) == 0x7f800000u) return false;
    }
    return true;
}
}
