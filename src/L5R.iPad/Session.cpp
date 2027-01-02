#include "Session.hpp"
#include <algorithm>
namespace emperor::online {
std::optional<Report> inspect(std::span<const uint8_t> bytes) {
    constexpr uint8_t magic[] = {'L', '5', 'R', 1};
    if (bytes.size() < 70 || !std::equal(std::begin(magic), std::end(magic), bytes.begin()) ||
        bytes.size() < 70u + bytes[69])
        return {};
    auto big = [&](int i) {
        uint32_t n = 0;
        for (int j = 0; j < 4; j++)
            n = n * 256 + bytes[i + j];
        return n;
    };
    auto server = big(4), oldest = big(8);
    if (!server || !oldest || server > INT32_MAX || oldest > INT32_MAX)
        return {};
    std::string_view name(reinterpret_cast<const char *>(bytes.data() + 70), bytes[69]);
    Report r{};
    std::copy_n(bytes.begin() + 12, 32, r.claimedReferee.begin());
    if (protocol > server)
        r.fit = Fit::serverTooOld;
    else if (protocol < std::min(server, oldest))
        r.fit = Fit::gameTooOld;
    else if (content != name)
        r.fit = protocol < server ? Fit::gameTooOld : Fit::different;
    else
        r.fit = protocol == server ? Fit::same : Fit::olderAccepted;
    return r;
}

namespace {
// OnlineNodes' non-security checksum. This first shape contains only ASCII.
uint64_t mix(uint64_t h, uint64_t value) {
    h = (h ^ value) * 0x9E3779B97F4A7C15ULL;
    return h ^ (h >> 29);
}
uint64_t textHash(std::string_view text) {
    uint64_t h = 0xCBF29CE484222325ULL;
    for (char c : text)
        h = (h ^ c) * 0x100000001B3ULL;
    return mix(h, text.size());
}
} // namespace
std::array<uint8_t, 64> hello() {
    // OnlineWords v7, zero based. This fixed shape is checked against the
    // C# encoder in interop, including its padding and catalogue fallback.
    struct Word {
        int index;
        std::string_view text;
    };
    constexpr Word fields[] = {{779, "type"},        {367, "protocolVersion"}, {243, "contentVersion"},
                               {558, "eventDeltas"}, {662, "playerName"},      {474, "catalogue"}};
    std::array<uint8_t, 64> out{0, 0, 16, 6};
    int i = 4;
    auto word = [&](int index) {
        out.at(i++) = 6;
        out.at(i++) = 128 | (index & 127);
        out.at(i++) = index >> 7;
    };
    uint64_t hash = 11;
    for (auto field : fields) {
        word(field.index);
        hash = mix(hash, textHash(field.text));
    }
    auto text = [&](std::string_view value) { hash = mix(hash, mix(3, textHash(value))); };
    word(406);
    text("hello");
    out.at(i++) = 64 + protocol;
    hash = mix(hash, mix(13, protocol));
    word(414);
    text(content);
    out.at(i++) = 2;
    hash = mix(hash, mix(5, 2));
    for (int j = 0; j < 2; ++j) {
        out.at(i++) = 5;
        out.at(i++) = 0;
        text("");
    }
    for (int j = 0; j < 4; ++j)
        out.at(i++) = hash >> (8 * j);
    return out;
}
} // namespace emperor::online
