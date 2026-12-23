#pragma once
// The meme sound on its way from MemeBoard to the effect inside Windows' sound engine.
// The app writes a one-second loop in a shared file; every copy of the effect reads it.
#include <cmath>
#include <cstddef>
#include <cstdint>

struct Feed {
    static constexpr int64_t Length = 48000;
    int32_t version;          // 1
    int32_t reserved;
    volatile int64_t written; // samples written since the file was made; changes after the samples do
    float ring[Length];       // mono, 48 kHz, volume already applied
};

/// Adds the meme sound to a recording. One per copy of the effect. It runs in Windows'
/// real-time audio thread, so it never waits, allocates or trusts what it reads.
class FeedReader {
    static constexpr int64_t Lead = 2400;   // 50 ms in hand before starting, for when a busy game delays the app
    static constexpr int64_t MaxLag = 5760; // 120 ms; further behind than this, jump forward
    const Feed* feed_ = nullptr;
    int64_t whole_ = 0;    // reading position
    double part_ = 0;      // and the fraction between two samples
    int64_t written_ = 0;
    bool playing_ = false;

    float At(int64_t i) const {
        const float x = i < 0 ? 0 : feed_->ring[i % Feed::Length];
        return x >= -1.0f && x <= 1.0f ? x : 0; // also turns "not a number" into silence
    }

    /// Between two samples for a fast microphone. For a slow one, a weighted average, so that
    /// sound too high for it fades instead of becoming a false low whistle.
    float Sample(double step) const {
        if (step <= 1) return static_cast<float>(At(whole_) * (1 - part_) + At(whole_ + 1) * part_);
        const int reach = static_cast<int>(step) + 1;
        double sum = 0, weights = 0;
        for (int i = -reach; i <= reach; i++) {
            const double w = 1 - std::fabs(i - part_) / step;
            if (w <= 0) continue;
            sum += w * At(whole_ + i);
            weights += w;
        }
        return static_cast<float>(sum / weights);
    }

    /// The same curve as Mixer.Limit in the app: untouched up to 0.8, never above 1.
    static float Limit(float x) {
        const float a = std::fabs(x);
        return a <= 0.8f ? x : std::copysign(0.8f + 0.2f * std::tanh((a - 0.8f) / 0.2f), x);
    }

public:
    void Attach(const Feed* feed) {
        feed_ = feed;
        whole_ = written_ = feed ? feed->written : 0; // never start in the middle of an old sound
        part_ = 0;
        playing_ = false;
    }

    int64_t Lag() const { return written_ - whole_; }

    /// Returns true if it added sound. Otherwise the recording is left exactly as it was.
    bool Mix(float* interleaved, uint32_t frames, uint32_t channels, double rate) {
        if (!feed_ || feed_->version != 1 || !(rate >= 1000)) return false;
        const double step = Feed::Length / rate;
        written_ = feed_->written;
        if (written_ < 0 || written_ > (INT64_MAX >> 1)) { written_ = whole_ = 0; playing_ = false; return false; }
        if (written_ < whole_) { whole_ = written_; playing_ = false; }
        if (written_ - whole_ > MaxLag) whole_ = written_ - Lead;
        if (!playing_ && written_ - whole_ < Lead) return false;
        playing_ = true;

        const int64_t ahead = static_cast<int64_t>(step) + 2; // samples needed past the position
        bool added = false;
        for (uint32_t i = 0; i < frames; i++) {
            if (whole_ + ahead > written_) { playing_ = false; break; }
            const float meme = Sample(step);
            if (meme != 0) {
                added = true;
                for (uint32_t c = 0; c < channels; c++) {
                    float& x = interleaved[i * channels + c];
                    x = Limit(x + meme);
                }
            }
            part_ += step;
            const int64_t jump = static_cast<int64_t>(part_);
            whole_ += jump;
            part_ -= static_cast<double>(jump);
        }
        return added;
    }
};
