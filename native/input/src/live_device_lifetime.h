#pragma once

#include <cstdint>
#include <mutex>

namespace hvinput {
// A device event waits only for host calls that already entered. The lease
// never waits for Vulkan completion and must not span Unity's AccessQueue.
class LiveDeviceLifetime {
public:
    class Lease {
    public:
        uint64_t Epoch() const noexcept { return epoch_; }
        bool Acquired() const {return lock_.owns_lock();}
        bool Matches(uint64_t epoch) const noexcept { return epoch != 0 && epoch_ == epoch; }

    private:
        friend class LiveDeviceLifetime;
        Lease(LiveDeviceLifetime& owner,std::try_to_lock_t)
            : lock_(owner.mutex_,std::try_to_lock), epoch_(lock_ && owner.active_ ? owner.epoch_ : 0) {}
        explicit Lease(LiveDeviceLifetime& owner)
            : lock_(owner.mutex_), epoch_(owner.active_ ? owner.epoch_ : 0) {}
        std::unique_lock<std::mutex> lock_;
        uint64_t epoch_;
    };

    Lease TryAcquire() {return Lease(*this,std::try_to_lock);}
    Lease Acquire() { return Lease(*this); }

    void Activate() {
        std::lock_guard<std::mutex> lock(mutex_);
        ++epoch_;
        active_ = true;
    }

    void Invalidate() {
        std::lock_guard<std::mutex> lock(mutex_);
        active_ = false;
    }

private:
    std::mutex mutex_;
    uint64_t epoch_{};
    bool active_{};
};
}
