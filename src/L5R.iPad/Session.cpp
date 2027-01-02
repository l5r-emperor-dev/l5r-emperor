#include "Session.hpp"
#include "Words.hpp"
#include <algorithm>
#include <vector>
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

namespace {
// A deliberately narrow parser for the v7 seat and first starter deal.
// Each accepted field contributes to the same checksum as OnlineNodes.
struct Invalid {};
void require(bool condition) {
    if (!condition)
        throw Invalid{};
}
std::string_view wordAt(uint64_t index) {
    static const auto words = [] {
        std::vector<std::string_view> result;
        auto rest = dictionary;
        while (!rest.empty()) {
            auto end = rest.find('\n');
            auto line = rest.substr(0, end);
            if (line.ends_with('\r'))
                line.remove_suffix(1);
            if (line.starts_with('|') && line.ends_with('|'))
                result.push_back(line.substr(1, line.size() - 2));
            if (end == rest.npos)
                break;
            rest.remove_prefix(end + 1);
        }
        return result;
    }();
    require(index < 780 && index < words.size());
    return words[index];
}
class Reader {
    std::span<const uint8_t> bytes;
    uint64_t hash = 11;

  public:
    uint8_t byte() {
        require(!bytes.empty());
        auto b = bytes.front();
        bytes = bytes.subspan(1);
        return b;
    }
    uint64_t varint() {
        uint64_t v = 0;
        for (unsigned i = 0; i <= 63; i += 7) {
            auto b = byte();
            require(i < 63 || b <= 1);
            v |= uint64_t(b & 127) << i;
            if (b < 128)
                return v;
        }
        throw Invalid{};
    }
    std::string text() {
        auto tag = byte();
        std::string s;
        if (tag >= 128)
            s = wordAt(tag - 128);
        else if (tag == 6)
            s = wordAt(varint());
        else if (tag == 7) {
            constexpr char hex[] = "0123456789abcdef";
            auto n = varint();
            require(n <= 64);
            for (; n; n--) {
                auto b = byte();
                s += hex[b >> 4];
                s += hex[b & 15];
            }
        } else {
            require(tag == 5);
            for (uint64_t piece; (piece = varint()) != 0;) {
                auto value = piece >> 2;
                switch (piece & 3) {
                case 1:
                    s += wordAt(value);
                    break;
                case 2:
                    require(value <= bytes.size() && value <= 128);
                    s.append(reinterpret_cast<const char *>(bytes.data()), value);
                    bytes = bytes.subspan(value);
                    break;
                case 3:
                    s.append(value & 7, '0');
                    s += std::to_string(value >> 3);
                    break;
                default:
                    throw Invalid{};
                }
                require(s.size() <= 128);
            }
        }
        require(std::all_of(s.begin(), s.end(), [](unsigned char c) { return c >= 32 && c < 127; }));
        return s;
    }

  public:
    Reader(std::span<const uint8_t> data, std::initializer_list<std::string_view> fields,
           bool delta = false)
        : bytes(data) {
        require(bytes.size() <= 4096 && byte() == 0 && byte() == 0);
        if (!delta)
            require(byte() == 16 && varint() == fields.size());
        for (auto field : fields) {
            if (!delta)
                require(text() == field);
            hash = mix(hash, textHash(field));
        }
    }
    std::string string() {
        auto s = text();
        hash = mix(hash, mix(3, textHash(s)));
        return s;
    }
    int small() {
        int v = byte() - 64;
        require(v >= 0 && v < 64);
        hash = mix(hash, mix(13, v));
        return v;
    }
    void null() {
        require(byte() == 0);
        hash = mix(hash, mix(5, 1));
    }

    bool repeated() {
        if (bytes.empty() || bytes.front() != 11)
            return false;
        byte();
        return true;
    }
    void deltaStart(unsigned field) { require(byte() == 13 && varint() == field + 1); }
    void deltaEnd() { require(varint() == 0); }
    bool missing() {
        require(!bytes.empty());
        return bytes.front() == 0;
    }
    void pair() { require(byte() == 17 && varint() == 2 && varint() == 4); }
    Contribution contribution() {
        require(byte() == 4 && varint() == 32);
        Contribution value;
        for (auto &b : value)
            b = byte();
        return value;
    }
    std::string digest() {
        auto id = text();
        require(id.size() == 64 && id.find_first_not_of("abcdef0123456789") == std::string::npos);
        return id;
    }
    void dealHash(const Deal &deal, std::string_view room);
    void finish(bool padded) {
        for (unsigned i = 0; i < 4; i++)
            require(byte() == uint8_t(hash >> (8 * i)));
        require(bytes.empty() || (padded && bytes.size() < 64 &&
                                  std::all_of(bytes.begin(), bytes.end(), [](auto b) { return b == 0; })));
    }
};
} // namespace
std::optional<Seat> reservation(std::span<const uint8_t> bytes) try {
    Reader r(bytes, {"roomCode", "playerId", "seatToken", "protocolVersion", "contentVersion"});
    Seat seat{r.string(), r.small(), r.string()};
    require(seat.room.size() == 8 &&
            seat.room.find_first_not_of("ABCDEFGHJKLMNPQRSTUVWXYZ23456789") == std::string::npos);
    require(seat.player <= 1 && seat.token.size() == 43 &&
            seat.token.find_first_not_of(
                "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_") == std::string::npos);
    require(r.small() == protocol && r.string() == content);
    r.finish(false);
    return seat;
} catch (Invalid) {
    return {};
}

namespace {
uint64_t stringHash(std::string_view s) { return mix(3, textHash(s)); }
uint64_t bytesHash(const Contribution &bytes) {
    uint64_t h = 17;
    for (auto b : bytes)
        h = (h ^ b) * 0x100000001B3ULL;
    return mix(h, bytes.size());
}
void Reader::dealHash(const Deal &deal, std::string_view room) {
    auto nil = mix(5, 1);
    auto add = [&](uint64_t h) { hash = mix(hash, h); };
    add(stringHash("deal"));
    add(stringHash(room));
    add(stringHash("starter"));
    add(stringHash(deal.referee));
    uint64_t list = 7;
    for (auto &v : deal.commitments)
        list = mix(list, v ? stringHash(*v) : nil);
    add(list);
    if (deal.values) {
        list = 7;
        for (auto &v : *deal.values)
            list = mix(list, bytesHash(v));
        add(list);
    } else
        add(nil);
    add(mix(13, 1));
    add(nil);
    add(nil);
}
} // namespace
std::optional<Deal> readDeal(std::span<const uint8_t> bytes, std::string_view room,
                             const Deal *previous) try {
    require(bytes.size() % 64 == 0);
    Reader r(bytes,
             {"type", "roomCode", "scenario", "refereeCommitment", "commitments", "values", "game",
              "deckCommitments", "deckSalt"},
             previous != nullptr);
    Deal deal = previous ? *previous : Deal{};
    if (previous && r.repeated()) {
        r.dealHash(deal, room);
        r.finish(true);
        return deal;
    }
    if (!previous) {
        require(r.text() == "deal" && r.text() == room && r.text() == "starter");
        deal.referee = r.digest();
    }
    const bool ready = deal.commitments[0] && deal.commitments[1];
    if (previous) {
        require(!previous->values);
        r.deltaStart(ready ? 5 : 4);
    }
    if (!ready) {
        r.pair();
        for (auto &entry : deal.commitments) {
            if (r.missing()) {
                require(!entry);
                r.byte();
            } else {
                auto next = r.digest();
                require(!entry || *entry == next);
                entry = next;
            }
        }
    }
    if (!previous || ready) {
        if (r.missing()) {
            require(!previous);
            r.byte();
        } else {
            require(deal.commitments[0] && deal.commitments[1]);
            r.pair();
            deal.values = std::array{r.contribution(), r.contribution()};
        }
    }
    if (previous)
        r.deltaEnd();
    else
        require(r.byte() == 65 && r.byte() == 0 && r.byte() == 0);
    r.dealHash(deal, room);
    r.finish(true);
    return deal;
} catch (Invalid) {
    return {};
}

std::string hexString(const Contribution &value) {
    constexpr char hex[] = "0123456789abcdef";
    std::string s;
    for (auto b : value) {
        s += hex[b >> 4];
        s += hex[b & 15];
    }
    return s;
}
namespace {
// New v7 shapes in the first game. Hello is always kind zero.
Packet dealPacket(const Contribution &data, bool reveal, bool afterCommit) {
    Packet packet{0, uint8_t(afterCommit ? 2 : 1), 16, 3};
    size_t i = 4;
    auto word = [&](int index) {
        packet.at(i++) = 6;
        packet.at(i++) = 128 | (index & 127);
        packet.at(i++) = index >> 7;
    };
    word(779);
    word(578);
    word(reveal ? 771 : 498);
    word(reveal ? 408 : 407);
    packet.at(i++) = 65; // game 1
    packet.at(i++) = reveal ? 4 : 7;
    packet.at(i++) = 32;
    for (auto b : data)
        packet.at(i++) = b;
    auto hash =
        mix(mix(mix(11, textHash("type")), textHash("game")), textHash(reveal ? "value" : "commitment"));
    hash = mix(hash, stringHash(reveal ? "reveal" : "commit"));
    hash = mix(hash, mix(13, 1));
    hash = mix(hash, reveal ? bytesHash(data) : stringHash(hexString(data)));
    for (int j = 0; j < 4; ++j)
        packet.at(i++) = hash >> (8 * j);
    return packet;
}
} // namespace
Packet commit(const Contribution &digest) { return dealPacket(digest, false, false); }
Packet reveal(const Contribution &value, bool committedOnConnection) {
    return dealPacket(value, true, committedOnConnection);
}
} // namespace emperor::online
