// Runs anywhere: g++ -std=c++17 -Wall -Werror -o feed_test feed_test.cpp && ./feed_test
#include "feed.h"
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <limits>
#include <memory>
#include <vector>

#define CHECK(x) do { if (!(x)) { printf("FAILED %s line %d: %s\n", __func__, __LINE__, #x); exit(1); } } while (0)

static std::unique_ptr<Feed> NewFeed() {
    auto f = std::make_unique<Feed>();
    memset(f.get(), 0, sizeof(Feed));
    f->version = 1;
    return f;
}

template <class F> static void Write(Feed& f, int n, F sample) {
    for (int i = 0; i < n; i++) f.ring[(f.written + i) % Feed::Length] = static_cast<float>(sample(f.written + i));
    f.written = f.written + n;
}

static float Constant(int64_t) { return 0.3f; }

static void LayoutMatchesTheApp() {
    CHECK(sizeof(Feed) == 192016);
    CHECK(offsetof(Feed, written) == 8 && offsetof(Feed, ring) == 16);
}

static void SilentFeedLeavesVoiceBitIdentical() {
    auto f = NewFeed();
    FeedReader r;
    std::vector<float> voice(960), before;
    for (size_t i = 0; i < voice.size(); i++) voice[i] = std::sin(i * 0.1f) * 1.7f; // even a voice that is too loud
    before = voice;
    for (const Feed* feed : {static_cast<const Feed*>(nullptr), static_cast<const Feed*>(f.get())}) {
        r.Attach(feed);
        CHECK(!r.Mix(voice.data(), 480, 2, 48000));
        CHECK(memcmp(voice.data(), before.data(), voice.size() * sizeof(float)) == 0);
    }
}

static void SoundIsAddedToEveryChannel() {
    auto f = NewFeed();
    FeedReader r;
    r.Attach(f.get());
    Write(*f, 4800, Constant);
    std::vector<float> b(960, 0.2f);
    CHECK(r.Mix(b.data(), 480, 2, 48000));
    for (size_t i = 100; i < b.size(); i++) CHECK(std::fabs(b[i] - 0.5f) < 0.001f);
}

static void ANewReaderIgnoresAnOldSound() {
    auto f = NewFeed();
    Write(*f, 4800, Constant);
    FeedReader r;
    r.Attach(f.get());
    std::vector<float> b(480);
    CHECK(!r.Mix(b.data(), 480, 1, 48000));
}

static void StopsWhenTheAppDies() {
    auto f = NewFeed();
    FeedReader r;
    r.Attach(f.get());
    Write(*f, 4800, Constant);
    std::vector<float> b(480);
    for (int i = 0; i < 10; i++) { std::fill(b.begin(), b.end(), 0.f); r.Mix(b.data(), 480, 1, 48000); }
    for (int i = 0; i < 500; i++) {
        std::fill(b.begin(), b.end(), 0.2f);
        CHECK(!r.Mix(b.data(), 480, 1, 48000));
        for (float x : b) CHECK(x == 0.2f);
    }
}

static void DriftStaysBounded() {
    for (int perSecond : {48010, 47990}) {
        auto f = NewFeed();
        FeedReader r;
        r.Attach(f.get());
        std::vector<float> b(480);
        double owed = 0;
        int silent = 0;
        for (int i = 0; i < 4 * 3600 * 100; i++) { // four hours in steps of 10 ms
            Write(*f, 480, Constant);
            owed += perSecond / 100.0;
            int n = static_cast<int>(owed);
            if (n > 480) n = n > 481 ? 481 : n;
            owed -= n;
            b.assign(n, 0.f);
            if (!r.Mix(b.data(), n, 1, 48000)) silent++;
            CHECK(r.Lag() >= 0 && r.Lag() <= 5760);
        }
        CHECK(silent < 1000); // under 0.1% of the time
    }
}

static void LoudSumNeverExceedsOne() {
    auto f = NewFeed();
    FeedReader r;
    r.Attach(f.get());
    Write(*f, 4800, [](int64_t) { return 1.f; });
    std::vector<float> b(480, 1.f);
    r.Mix(b.data(), 480, 1, 48000);
    for (float x : b) CHECK(x <= 1.f);
}

/// Microphones run at many speeds; Bluetooth ones are often 16000. The pitch must stay right.
static void KeepsThePitchAtOtherSpeeds() {
    for (int rate : {8000, 16000, 44100, 48000, 96000}) {
        auto f = NewFeed();
        FeedReader r;
        r.Attach(f.get());
        std::vector<float> out;
        std::vector<float> b(rate / 100);
        for (int i = 0; i < 110; i++) {
            Write(*f, 480, [](int64_t n) { return 0.5 * std::sin(2 * 3.14159265358979 * 1000 * n / 48000); });
            std::fill(b.begin(), b.end(), 0.f);
            r.Mix(b.data(), static_cast<uint32_t>(b.size()), 1, rate);
            if (i >= 10) out.insert(out.end(), b.begin(), b.end());
        }
        int ups = 0;
        float peak = 0;
        for (size_t i = 1; i < out.size(); i++) { ups += out[i - 1] < 0 && out[i] >= 0; peak = std::max(peak, out[i]); }
        CHECK(std::abs(ups - 1000) <= 10);
        CHECK(peak > 0.4f && peak < 0.52f);
    }
}

/// Sound too high for a slow microphone must fade instead of turning into a false low whistle.
static void HighSoundsDoNotWhistleOnSlowMicrophones() {
    auto f = NewFeed();
    FeedReader r;
    r.Attach(f.get());
    Write(*f, 4800, [](int64_t n) { return 0.5 * std::sin(2 * 3.14159265358979 * 15000 * n / 48000); });
    std::vector<float> b(480);
    r.Mix(b.data(), 480, 1, 16000);
    for (size_t i = 20; i < b.size(); i++) CHECK(std::fabs(b[i]) < 0.06f);
}

static void BadDataAddsNothing() {
    for (float bad : {std::numeric_limits<float>::quiet_NaN(), 5.f, -std::numeric_limits<float>::infinity()}) {
        auto f = NewFeed();
        FeedReader r;
        r.Attach(f.get());
        Write(*f, 4800, [bad](int64_t) { return bad; });
        std::vector<float> b(480, 0.2f);
        CHECK(!r.Mix(b.data(), 480, 1, 48000));
        for (float x : b) CHECK(x == 0.2f);
    }
    for (int64_t position : {static_cast<int64_t>(-5000), std::numeric_limits<int64_t>::min(), std::numeric_limits<int64_t>::max()}) {
        auto f = NewFeed();
        FeedReader r;
        r.Attach(f.get());
        Write(*f, 4800, Constant);
        std::vector<float> b(480);
        r.Mix(b.data(), 480, 1, 48000);
        f->written = position; // damaged; must not crash
        for (int i = 0; i < 50; i++) r.Mix(b.data(), 480, 1, 48000);
        f->written = 0;
        for (int i = 0; i < 20; i++) { Write(*f, 480, Constant); std::fill(b.begin(), b.end(), 0.f); r.Mix(b.data(), 480, 1, 48000); }
        CHECK(std::fabs(b[479] - 0.3f) < 0.001f); // works again
    }
    auto f = NewFeed();
    FeedReader r;
    r.Attach(f.get());
    f->version = 2;
    Write(*f, 4800, Constant);
    std::vector<float> b(480);
    CHECK(!r.Mix(b.data(), 480, 1, 48000));
}

int main() {
    LayoutMatchesTheApp();
    SilentFeedLeavesVoiceBitIdentical();
    SoundIsAddedToEveryChannel();
    ANewReaderIgnoresAnOldSound();
    StopsWhenTheAppDies();
    DriftStaysBounded();
    LoudSumNeverExceedsOne();
    KeepsThePitchAtOtherSpeeds();
    HighSoundsDoNotWhistleOnSlowMicrophones();
    BadDataAddsNothing();
    puts("all feed tests passed");
}
