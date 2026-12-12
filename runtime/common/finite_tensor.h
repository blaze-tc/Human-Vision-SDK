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
    // Absolute IEEE-754 bit patterns are ordered as unsigned integers.
    // Four independent accumulators avoid a horizontal reduction and branch
    // per vector in dense pose outputs, including on the NPU validation path.
    const auto magnitude = vdupq_n_u32(0x7fffffffu);
    auto a = vdupq_n_u32(0), b = a, c = a, d = a;
    const auto accumulate = [magnitude](uint32x4_t hi, const float* ptr) {
        return vmaxq_u32(hi, vandq_u32(vreinterpretq_u32_f32(vld1q_f32(ptr)), magnitude));
    };
    for (; count - i >= 16; i += 16) {
        a = accumulate(a, values + i);
        b = accumulate(b, values + i + 4);
        c = accumulate(c, values + i + 8);
        d = accumulate(d, values + i + 12);
    }
    a = vmaxq_u32(vmaxq_u32(a, b), vmaxq_u32(c, d));
    for (; count - i >= 4; i += 4) a = accumulate(a, values + i);
    if (vmaxvq_u32(a) >= 0x7f800000u) return false;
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
