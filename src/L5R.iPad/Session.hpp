#pragma once
#include <array>
#include <cstdint>
#include <optional>
#include <span>
#include <string>
#include <string_view>

namespace emperor::online {
inline constexpr int protocol = 7;
inline constexpr std::string_view content = "emperor-lion-crane-0.5.0";
enum class Fit { same, olderAccepted, gameTooOld, serverTooOld, different };
using KeyId = std::array<uint8_t, 32>;
struct Report {
    Fit fit;
    KeyId claimedReferee;
    bool compatible() const { return fit == Fit::same || fit == Fit::olderAccepted; }
};
// A report is public, unauthenticated data. Only loopback can supply its own pin.
std::optional<Report> inspect(std::span<const uint8_t> health);
// First frame only. No player name or shared catalogue assumed.
std::array<uint8_t, 64> hello();

struct Seat {
    std::string room;
    int player;
    std::string token;
};
// Only the initial v7 reservation and first starter scenario are supported.
std::optional<Seat> reservation(std::span<const uint8_t> bytes);

using Contribution = std::array<uint8_t, 32>;
struct Deal {
    std::string referee;
    std::array<std::optional<std::string>, 2> commitments;
    std::optional<std::array<Contribution, 2>> values;
    bool operator==(const Deal &) const = default;
};
// Pass only the last accepted deal for this connection. Start fresh on reconnect.
std::optional<Deal> readDeal(std::span<const uint8_t>, std::string_view room,
                             const Deal *previous = nullptr);
using Packet = std::array<uint8_t, 64>;
Packet commit(const Contribution &digest);
Packet reveal(const Contribution &value, bool committedOnConnection);
std::string hexString(const Contribution &);
} // namespace emperor::online
