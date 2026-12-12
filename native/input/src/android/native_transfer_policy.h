#pragma once
#include <vulkan/vulkan_core.h>

namespace hvinput {
// Memory caching affects CPU reads. Coherency independently controls invalidation.
struct ReadbackTypes {
  uint32_t original = UINT32_MAX, selected = UINT32_MAX;
  bool Coherent(const VkPhysicalDeviceMemoryProperties& memory) const {
    return selected != UINT32_MAX &&
           (memory.memoryTypes[selected].propertyFlags & VK_MEMORY_PROPERTY_HOST_COHERENT_BIT) != 0;
  }
  bool TryFallback(VkResult failure) {
    if (selected == original || (failure != VK_ERROR_OUT_OF_HOST_MEMORY &&
        failure != VK_ERROR_OUT_OF_DEVICE_MEMORY && failure != VK_ERROR_MEMORY_MAP_FAILED)) return false;
    selected = original;
    return true;
  }
};

inline ReadbackTypes SelectReadbackTypes(const VkPhysicalDeviceMemoryProperties& memory,
                                         uint32_t allowed, bool prefer_cached) {
  const auto first = [&](VkMemoryPropertyFlags flags) {
    flags |= VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT;
    for (uint32_t i=0; i<memory.memoryTypeCount; ++i)
      if ((allowed & (1u<<i)) && (memory.memoryTypes[i].propertyFlags & flags) == flags)
        return i;
    return UINT32_MAX;
  };
  auto original = first(VK_MEMORY_PROPERTY_HOST_COHERENT_BIT);
  if (original == UINT32_MAX) original = first(0);
  ReadbackTypes result{original,original};
  if (!prefer_cached || original == UINT32_MAX ||
      (memory.memoryTypes[original].propertyFlags & VK_MEMORY_PROPERTY_HOST_CACHED_BIT)) return result;
  auto cached = first(VK_MEMORY_PROPERTY_HOST_CACHED_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT);
  if (cached == UINT32_MAX) cached = first(VK_MEMORY_PROPERTY_HOST_CACHED_BIT);
  if (cached != UINT32_MAX) result.selected = cached;
  return result;
}
} // namespace hvinput
